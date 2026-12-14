using ChessClient;

namespace Chess.Tests;

internal static class DeploymentTests
{
    public static Task ClientServerConfigAsync()
    {
        string path = Path.Combine(AppContext.BaseDirectory, "server.json");
        string? previous = File.Exists(path) ? File.ReadAllText(path) : null;
        try
        {
            File.WriteAllText(path, """
                {"host":"20.1.2.3","port":9000,"certificateSha256":"0123456789ABCDEF0123456789ABCDEF0123456789ABCDEF0123456789ABCDEF"}
                """);
            Check.That(ServerAddress.Load() is { Host: "20.1.2.3", Port: 9000,
                CertificateSha256: "0123456789ABCDEF0123456789ABCDEF0123456789ABCDEF0123456789ABCDEF" }, "Invalid hosted client config.");
            File.WriteAllText(path, """
                {"host":"chess.example.net","port":443}
                """);
            Check.That(ServerAddress.Load() is { Host: "chess.example.net", Port: 443, CertificateSha256: null }, "DNS host config.");
            foreach (string invalid in new[]
            {
                "{", "{}", "{\"host\":\"bad host\",\"port\":9000}",
                "{\"host\":\"chess.example.net\",\"port\":70000}",
                "{\"host\":\"chess.example.net\",\"port\":9000,\"certificateSha256\":\"bad\"}",
                "{\"host\":\"chess.example.net\",\"port\":9000,\"unexpected\":true}"
            })
            {
                File.WriteAllText(path, invalid);
                try { _ = ServerAddress.Load(); throw new InvalidOperationException("Rejected bad server.json."); }
                catch (InvalidDataException) { }
            }
            return Task.CompletedTask;
        }
        finally
        {
            if (previous is null) File.Delete(path);
            else File.WriteAllText(path, previous);
        }
    }
}
