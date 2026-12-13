using System.Net;
using System.Security.Cryptography.X509Certificates;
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
        string? Env(string key) => Environment.GetEnvironmentVariable(key);
        string data = Path.GetFullPath(Env("CHESS_DATA_DIR") ?? Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "NT106Chess"));
        Directory.CreateDirectory(data);
        IPAddress bind = IPAddress.Parse(Env("CHESS_BIND") ?? "127.0.0.1");
        using X509Certificate2? cert = Env("CHESS_TLS_PFX") is { Length: > 0 } pfx
            ? X509CertificateLoader.LoadPkcs12FromFile(pfx, Env("CHESS_TLS_PASSWORD"),
                OperatingSystem.IsWindows() ? X509KeyStorageFlags.DefaultKeySet : X509KeyStorageFlags.EphemeralKeySet)
            : null;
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
        var accounts = new AccountService(store);
        var reset = new PasswordResetService(store, sender, log);
        // TODO: Thành viên phụ trách luật cờ gắn lớp triển khai IChessRules tại đây.
        IChessRules? rules = null;
        var engine = Env("CHESS_STOCKFISH_PATH");
        var games = new GameCoordinator(rules, options.ReadyTimeout, log, db, engine: engine);
        var ai = new ChessAI(Env("OPENAI_API_KEY"), Env("CHESS_OPENAI_MODEL") ?? "gpt-4.1-mini");
        var router = new PacketRouter(store, accounts, reset, games, log, ai, engine);
        var server = new TcpGameServer(options, router, reset, games, log);
        Console.WriteLine($"Storage={store.GetType().Name} Rules={games.RulesMode} Mail={sender.Mode} Stockfish={File.Exists(engine)} OpenAI={ai.Enabled}");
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
