using System.Net;
using System.Security.Cryptography.X509Certificates;
using ChessSever;
using ChessSever.Accounts;
using ChessSever.Game;
using ChessSever.Mail;
using ChessSever.Networking;
using ChessSever.Routing;

Console.OutputEncoding = System.Text.Encoding.UTF8;
if (args.Contains("--help"))
{
    Console.WriteLine("dotnet run --project ChessSever [-- --demo-mail]");
    Console.WriteLine("CHESS_BIND=127.0.0.1; CHESS_PORT=9000; CHESS_DATA_DIR=<local directory>");
    Console.WriteLine("LAN: CHESS_TLS_PFX, CHESS_TLS_PASSWORD; mail: CHESS_SMTP_HOST/PORT/FROM/USER/PASSWORD/SECURITY");
    return;
}

try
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
        Address = bind, Port = int.Parse(Env("CHESS_PORT") ?? "9000"), Certificate = cert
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
    using var store = new FileAccountStore(Path.Combine(data, "accounts.json"));
    var accounts = new AccountService(store);
    var reset = new PasswordResetService(store, sender, log);
    var games = new GameCoordinator(new ScriptedChessRules(), options.ReadyTimeout, log);
    var router = new PacketRouter(store, accounts, reset, games, log);
    var server = new TcpGameServer(options, router, reset, games, log);
    using var stop = new CancellationTokenSource();
    ConsoleCancelEventHandler onCancel = (_, e) => { e.Cancel = true; stop.Cancel(); };
    Console.CancelKeyPress += onCancel;
    Console.WriteLine("Online Chess — server TCP .NET 10. Ctrl+C để dừng.");
    Console.WriteLine($"Tài khoản: file cục bộ tại {data}. Luật cờ: ScriptedDemo. Email: {sender.Mode}.");
    if (cert is not null)
        Console.WriteLine($"SHA-256 chứng chỉ (chép vào client demo): {Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(cert.RawData))}");
    try { await server.RunAsync(stop.Token); }
    finally { Console.CancelKeyPress -= onCancel; }
}
catch (Exception ex)
{
    Console.Error.WriteLine($"Không khởi động được server ({ex.GetType().Name}). Kiểm tra cổng, file dữ liệu và biến cấu hình.");
    Environment.ExitCode = 1;
}
