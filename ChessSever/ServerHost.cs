using System.Net;
using System.Security.Cryptography.X509Certificates;
using System.Text.Json;
using ChessSever.Accounts;
using ChessSever.Database;
using ChessSever.Services;
using ChessSever.Game;
using ChessSever.Mail;
using ChessSever.Networking;
using ChessSever.Routing;

namespace ChessSever;

public static class ServerHost
{
    public static async Task RunAsync(string[] args, CancellationToken ct, Action<ServerMonitor, string>? ready = null)
    {
        bool hosted = args.Contains("--hosted");
        Dictionary<string, string>? config = null;
        if (hosted)
        {
            int configIndex = Array.IndexOf(args, "--config");
            if (configIndex >= 0 && (configIndex + 1 >= args.Length || string.IsNullOrWhiteSpace(args[configIndex + 1])))
                throw new ArgumentException("--config cần đường dẫn hosting.json.");
            string fileName = configIndex >= 0
                ? Path.GetFullPath(args[configIndex + 1])
                : Path.Combine(AppContext.BaseDirectory, "hosting.json");
            config = JsonSerializer.Deserialize<Dictionary<string, string>>(File.ReadAllText(fileName))
                ?? throw new InvalidDataException("hosting.json");
        }
        string? Env(string key) => Environment.GetEnvironmentVariable(key) ?? config?.GetValueOrDefault(key);
        string? FilePath(string key) => Env(key) is { Length: > 0 } path
            ? Path.GetFullPath(path, hosted ? AppContext.BaseDirectory : Environment.CurrentDirectory) : null;
        string data = Path.GetFullPath(FilePath("CHESS_DATA_DIR") ?? Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "NT106Chess"));
        Directory.CreateDirectory(data);
        IPAddress bind = IPAddress.Parse(Env("CHESS_BIND") ?? (hosted ? "0.0.0.0" : "127.0.0.1"));
        using X509Certificate2? cert = FilePath("CHESS_TLS_PFX") is { } pfx
            ? X509CertificateLoader.LoadPkcs12FromFile(pfx, Env("CHESS_TLS_PASSWORD"),
                OperatingSystem.IsWindows() ? X509KeyStorageFlags.DefaultKeySet : X509KeyStorageFlags.EphemeralKeySet)
            : null;
        if (hosted && (cert == null || cert.NotAfter <= DateTime.Now || cert.NotBefore > DateTime.Now))
            throw new InvalidDataException("Cần chứng chỉ TLS còn hiệu lực cho máy chủ Internet.");
        var options = new ServerOptions
        {
            Address = bind,
            Port = int.Parse(Env("CHESS_PORT") ?? "9000"),
            Certificate = cert
        };
        options.Validate();
        IMailSender sender;
        if (args.Contains("--demo-mail"))
        {
            if (!IPAddress.IsLoopback(bind)) throw new ArgumentException("--demo-mail chỉ chạy với địa chỉ loopback.");
            sender = new PickupMailSender(Path.Combine(data, "mail"));
            Console.WriteLine($"Email mô phỏng lưu tại: {Path.Combine(data, "mail")}");
        }
        else if (Env("CHESS_SMTP_HOST") is { Length: > 0 } host)
        {
            string security = Env("CHESS_SMTP_SECURITY") ?? "StartTls";
            if (security is not ("StartTls" or "SslOnConnect"))
                throw new ArgumentException("CHESS_SMTP_SECURITY phải là StartTls hoặc SslOnConnect.");
            string from = AccountService.NormalizeEmail(Env("CHESS_SMTP_FROM"));
            string? user = Env("CHESS_SMTP_USER");
            string? password = Env("CHESS_SMTP_PASSWORD");
            if (!string.IsNullOrWhiteSpace(user) && string.IsNullOrWhiteSpace(password))
                throw new ArgumentException("Thiếu CHESS_SMTP_PASSWORD.");
            int port = int.Parse(Env("CHESS_SMTP_PORT") ?? (security == "SslOnConnect" ? "465" : "587"));
            if (port is < 1 or > 65535) throw new ArgumentException("Cổng SMTP không hợp lệ.");
            sender = new SmtpMailSender(new(host, port, from, user, password, security == "SslOnConnect"));
        }
        else sender = new DisabledMailSender();

        var log = new ServerLog();
        var sql = Env("CHESS_SQL_CONNECTION");
        var db = string.IsNullOrWhiteSpace(sql) ? null : new ChessDatabase(sql);
        string file = Path.Combine(data, "accounts.json");
        using var local = db == null ? new FileAccountStore(file) : null;
        if (db != null) await db.ImportAsync(file, ct);
        IAccountStore store = (IAccountStore?)db ?? local!;
        var codes = new EmailCodeService(store, sender, log);
        var accounts = new AccountService(store, codes);
        IChessRules rules = new StandardChessRules();
        var engine = FilePath("CHESS_STOCKFISH_PATH");
        var games = new GameCoordinator(rules, options.ReadyTimeout, log, db, engine: engine);
        var ai = new ChessAI(Env("OPENAI_API_KEY"), Env("CHESS_OPENAI_MODEL") ?? "gpt-4.1-mini",
            moderationKey: Env("CHESS_MODERATION_API_KEY"));
        var router = new PacketRouter(store, accounts, codes, games, log, ai, engine);
        var server = new TcpGameServer(options, router, codes, games, log);
        Console.WriteLine($"Storage={store.GetType().Name} Rules={games.RulesMode} Mail={sender.Mode} Stockfish={File.Exists(engine)} Moderation={ai.ModerationEnabled} Coach={ai.CoachEnabled}");
        if (cert is not null)
            Console.WriteLine($"SHA-256 chứng chỉ (chép vào client demo): {Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(cert.RawData))}");
        using var stop = CancellationTokenSource.CreateLinkedTokenSource(ct);
        var running = server.RunAsync(stop.Token);
        try
        {
            int port = await server.Started;
            ready?.Invoke(new(server, games, router, log), $"{options.Address}:{port}");
        }
        catch { stop.Cancel(); await running; throw; }
        await running;
    }
}
