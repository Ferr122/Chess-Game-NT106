using System.Net;
using System.Security.Cryptography.X509Certificates;

namespace ChessSever;

public sealed record ServerOptions
{
    public IPAddress Address { get; init; } = IPAddress.Loopback;
    public int Port { get; init; } = 9000;
    public int MaxConnections { get; init; } = 100;
    public int OutgoingMessages { get; init; } = 32;
    public int OutgoingBytes { get; init; } = 128 * 1024;
    public TimeSpan FrameTimeout { get; init; } = TimeSpan.FromSeconds(10);
    public TimeSpan WriteTimeout { get; init; } = TimeSpan.FromSeconds(5);
    public TimeSpan HeartbeatInterval { get; init; } = TimeSpan.FromSeconds(5);
    public TimeSpan IdleTimeout { get; init; } = TimeSpan.FromSeconds(20);
    public TimeSpan ReadyTimeout { get; init; } = TimeSpan.FromSeconds(30);
    public X509Certificate2? Certificate { get; init; }

    public void Validate()
    {
        if (Port is < 0 or > 65535 || MaxConnections < 1 || OutgoingMessages < 1
            || OutgoingBytes < 1024 || HeartbeatInterval <= TimeSpan.Zero
            || IdleTimeout <= HeartbeatInterval || ReadyTimeout <= TimeSpan.Zero)
            throw new ArgumentException("Cấu hình server không hợp lệ.");
        if (!IPAddress.IsLoopback(Address) && Certificate is null)
            throw new ArgumentException("Cấu hình CHESS_TLS_PFX trước khi mở server ra LAN/Internet.");
        if (Certificate is { HasPrivateKey: false })
            throw new ArgumentException("Chứng chỉ server cần có private key.");
    }
}
