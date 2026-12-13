using System.Collections.Concurrent;
using System.Net.Security;
using System.Net.Sockets;
using System.Security.Cryptography;
using System.Security.Cryptography.X509Certificates;
using Shared.Protocol;

namespace Shared.Networking;

// One reader owns the socket. Requests wait by ID; server events arrive independently.
public sealed class ChessConnection : IAsyncDisposable
{
    private readonly TcpClient _client;
    private readonly Stream _stream;
    private readonly SemaphoreSlim _writeGate = new(1, 1);
    private readonly CancellationTokenSource _stop = new();
    private readonly ConcurrentDictionary<string, TaskCompletionSource<Packet>> _pending = new();
    private Task _receiveTask = Task.CompletedTask;
    private int _closed;
    private int _started;
    public event Action<Packet>? EventReceived;
    public event Action<string>? Disconnected;
    public bool IsConnected => Volatile.Read(ref _closed) == 0;

    private ChessConnection(TcpClient client, Stream stream)
    {
        _client = client;
        _stream = stream;
    }

    public static async Task<ChessConnection> ConnectAsync(string host, int port, bool tls,
        CancellationToken ct, string? certificateSha256 = null)
    {
        var client = new TcpClient { NoDelay = true };
        Stream? stream = null;
        try
        {
            using var timeout = CancellationTokenSource.CreateLinkedTokenSource(ct);
            timeout.CancelAfter(TimeSpan.FromSeconds(8));
            await client.ConnectAsync(host, port, timeout.Token).ConfigureAwait(false);
            stream = client.GetStream();
            if (tls)
            {
                RemoteCertificateValidationCallback? validate = null;
                if (!string.IsNullOrWhiteSpace(certificateSha256))
                {
                    byte[] expected = Convert.FromHexString(certificateSha256.Replace(":", ""));
                    if (expected.Length != 32) throw new ArgumentException("SHA-256 phải có 64 ký tự hex.");
                    validate = (_, cert, _, errors) =>
                    {
                        if (cert is null || (errors & SslPolicyErrors.RemoteCertificateNameMismatch) != 0)
                            return false;
                        using var actual = X509CertificateLoader.LoadCertificate(cert.GetRawCertData());
                        return DateTime.UtcNow >= actual.NotBefore.ToUniversalTime()
                            && DateTime.UtcNow <= actual.NotAfter.ToUniversalTime()
                            && CryptographicOperations.FixedTimeEquals(expected, SHA256.HashData(actual.RawData));
                    };
                }
                var ssl = new SslStream(stream, false, validate);
                stream = ssl;
                await ssl.AuthenticateAsClientAsync(new SslClientAuthenticationOptions
                {
                    TargetHost = host
                }, timeout.Token).ConfigureAwait(false);
            }
            return new ChessConnection(client, stream);
        }
        catch
        {
            stream?.Dispose();
            client.Dispose();
            throw;
        }
    }

    // Attach event handlers before starting, so the initial Hello cannot be missed.
    public void Start()
    {
        if (Interlocked.Exchange(ref _started, 1) != 0)
            throw new InvalidOperationException("Vòng nhận đã chạy.");
        _receiveTask = ReceiveAsync();
    }

    public async Task<Packet> RequestAsync<T>(string type, T data, CancellationToken ct = default)
    {
        if (!IsConnected) throw new IOException("Chưa kết nối máy chủ.");
        var request = Packet.Request(type, data);
        var waiter = new TaskCompletionSource<Packet>(TaskCreationOptions.RunContinuationsAsynchronously);
        _pending[request.RequestId!] = waiter;
        // Close completes all pending waiters. Linking the wait to _stop can cancel a
        // response that was already received immediately before EOF (e.g. Logout).
        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(ct);
        timeout.CancelAfter(TimeSpan.FromSeconds(12));
        try
        {
            using var sending = CancellationTokenSource.CreateLinkedTokenSource(timeout.Token, _stop.Token);
            await SendAsync(request, sending.Token).ConfigureAwait(false);
            return await waiter.Task.WaitAsync(timeout.Token).ConfigureAwait(false);
        }
        catch (OperationCanceledException) when (!ct.IsCancellationRequested && !_stop.IsCancellationRequested)
        {
            Close("Máy chủ không phản hồi kịp. Kết nối lại để kiểm tra trạng thái.");
            throw new TimeoutException("Máy chủ không phản hồi kịp.");
        }
        finally { _pending.TryRemove(request.RequestId!, out _); }
    }

    private async Task SendAsync(Packet packet, CancellationToken ct)
    {
        await _writeGate.WaitAsync(ct).ConfigureAwait(false);
        try { await PacketCodec.WriteAsync(_stream, packet, ct).ConfigureAwait(false); }
        catch { Close("Không gửi được dữ liệu."); throw; }
        finally { _writeGate.Release(); }
    }

    private async Task ReceiveAsync()
    {
        string reason = "Máy chủ đã đóng kết nối.";
        using var idle = CancellationTokenSource.CreateLinkedTokenSource(_stop.Token);
        TimeSpan silence = TimeSpan.FromSeconds(20);
        try
        {
            while (!_stop.IsCancellationRequested)
            {
                // A half-open TCP connection may never deliver EOF or another frame.
                idle.CancelAfter(silence);
                Packet? packet = await PacketCodec.ReadAsync(_stream, idle.Token).ConfigureAwait(false);
                if (packet is null) break;
                if (packet.Type == "Hello" && packet.Kind == "event")
                    silence = TimeSpan.FromSeconds(Math.Clamp(3.0 * packet.Read<ServerHello>().HeartbeatSeconds, 15, 3600));
                if (packet.Kind == "response" && packet.RequestId is { } id)
                {
                    if (_pending.TryGetValue(id, out var waiter)) waiter.TrySetResult(packet);
                }
                else if (packet.Kind == "event" && packet.Type == "Ping")
                    await SendAsync(Packet.Request("Pong", new { }), idle.Token).ConfigureAwait(false);
                else if (packet.Kind == "event") EventReceived?.Invoke(packet);
            }
        }
        catch (OperationCanceledException) { reason = "Kết nối đã đóng hoặc quá thời gian nhận dữ liệu."; }
        catch (ObjectDisposedException) when (_stop.IsCancellationRequested) { reason = "Đã ngắt kết nối."; }
        catch (Exception ex) when (ex is IOException or SocketException or System.Text.Json.JsonException)
        { reason = "Mất kết nối máy chủ."; }
        finally { Close(reason); }
    }

    private void Close(string reason)
    {
        if (Interlocked.Exchange(ref _closed, 1) != 0) return;
        _stop.Cancel();
        _client.Dispose();
        foreach (var waiter in _pending.Values) waiter.TrySetException(new IOException(reason));
        Disconnected?.Invoke(reason);
    }

    public async ValueTask DisposeAsync()
    {
        Close("Đã ngắt kết nối.");
        await _receiveTask.ConfigureAwait(false);
        _stream.Dispose();
        // Gates remain valid until any outstanding RequestAsync has unwound.
    }
}
