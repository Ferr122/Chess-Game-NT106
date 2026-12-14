using ChessSever;
using System.ServiceProcess;

if (OperatingSystem.IsWindows() && args.Length > 0 && args[0] == "--service")
{
    int configIndex = Array.IndexOf(args, "--config");
    if (configIndex >= 0 && (configIndex + 1 >= args.Length || string.IsNullOrWhiteSpace(args[configIndex + 1])))
        throw new ArgumentException("--config cần đường dẫn hosting.json.");
    string? configPath = configIndex >= 0 ? args[configIndex + 1] : null;
    using var service = new ChessWindowsService(configPath);
    ServiceBase.Run(service);
    return;
}

Console.OutputEncoding = System.Text.Encoding.UTF8;
if (args.Contains("--help"))
{
    Console.WriteLine("dotnet run --project ChessSever [-- --demo-mail]");
    Console.WriteLine("--hosted loads hosting.json with TLS. On Windows: --service [--config <path>].");
    Console.WriteLine("CHESS_BIND=127.0.0.1; CHESS_PORT=9000; CHESS_DATA_DIR=<local directory>");
    Console.WriteLine("LAN: CHESS_TLS_PFX, CHESS_TLS_PASSWORD; mail: CHESS_SMTP_HOST/PORT/FROM/USER/PASSWORD/SECURITY");
    return;
}

using var stop = new CancellationTokenSource();
Console.CancelKeyPress += (_, e) => { e.Cancel = true; stop.Cancel(); };
try
{
    Console.WriteLine("Cờ vua trực tuyến - Nhấn Ctrl+C để dừng máy chủ.");
    await ServerHost.RunAsync(args, stop.Token);
}
catch (Exception ex)
{
    Console.Error.WriteLine($"Không khởi động được máy chủ ({ex.GetType().Name}). Kiểm tra cổng, tệp dữ liệu và biến cấu hình.");
    Environment.ExitCode = 1;
}
