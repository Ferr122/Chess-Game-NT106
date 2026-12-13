using ChessSever;

Console.OutputEncoding = System.Text.Encoding.UTF8;
if (args.Contains("--help"))
{
    Console.WriteLine("dotnet run --project ChessSever [-- --demo-mail]");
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
