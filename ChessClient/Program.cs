namespace ChessClient;

internal static class Program
{
    [STAThread]
    private static void Main()
    {
        ApplicationConfiguration.Initialize();
        ServerAddress? address;
        try { address = ServerAddress.Load(); }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException or InvalidDataException or System.Text.Json.JsonException)
        {
            MessageBox.Show("Không đọc được cấu hình server.json. Hãy kiểm tra lại bản cài đặt game.",
                "Cờ vua trực tuyến", MessageBoxButtons.OK, MessageBoxIcon.Error);
            return;
        }
        Application.Run(new MainForm(address));
    }
}
