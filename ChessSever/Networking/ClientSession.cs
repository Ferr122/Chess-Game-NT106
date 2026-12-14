using System.Net;
using System.Net.Security;
using System.Net.Sockets;
using System.Security.Authentication;
using System.Text.Json;
using ChessSever.Game;
using ChessSever.Services;
using Shared;
using Shared.Protocol;

namespace ChessSever.Networking;

public sealed class ClientSession
{
    private readonly TcpClient _client;
    private readonly ServerOptions _options;
    private readonly ServerLog _log;
    private readonly BoundedOutbox _outbox;
    private readonly CancellationTokenSource _stop = new();
    private readonly AttemptLimiter _requests = new(capacity: 4);
    private int _closing;
    private long _lastSeen = Environment.TickCount64;
    private long _lastPing = Environment.TickCount64;
    private string _closeReason = "Disconnected";
    public string Id { get; } = Guid.NewGuid().ToString("N");
    public string RemoteAddress { get; }
    public UserInfo? User { get; internal set; }
    internal GameRoom? Room { get; set; }
    internal GameRoom? Watching { get; set; }
    // Guarded by the active room's gate. The seat stays reserved until this monotonic deadline.
    internal long? ResumeUntil { get; set; }
    internal string DepartureReason { get; set; } = "OpponentDisconnected";
    internal LinkedListNode<ClientSession>? QueueNode { get; set; }
    internal string QueueMode { get; set; } = "ranked";
    internal int Rating { get; set; }
    internal long WaitingSince { get; set; }
    internal string? Invite { get; set; }
    internal string? IncomingInvite { get; set; }
    internal MatchState? LastMatch { get; set; }
    internal string? Rematch { get; set; }
    public bool IsClosing => Volatile.Read(ref _closing) != 0;
    public string CloseReason => _closeReason;

    public ClientSession(TcpClient client, ServerOptions options, ServerLog log)
    {
        _client = client;
        _client.NoDelay = true;
        _options = options;
        _log = log;
        RemoteAddress = ((IPEndPoint)client.Client.RemoteEndPoint!).Address.ToString();
        _outbox = new(options.OutgoingMessages, options.OutgoingBytes);
    }

    public bool Send(Packet packet)
    {
        if (IsClosing) return false;
        if (_outbox.TryQueue(PacketCodec.Encode(packet))) return true;
        Close("SlowConsumer");
        return false;
    }

    public void Close(string reason)
    {
        if (Interlocked.Exchange(ref _closing, 1) == 0) _closeReason = reason;
        _stop.Cancel();
        _outbox.Complete();
        _client.Dispose();
    }

    public void CloseAfterSending(Packet final, string reason)
    {
        if (Interlocked.Exchange(ref _closing, 1) != 0) return;
        _closeReason = reason;
        if (!_outbox.TryQueue(PacketCodec.Encode(final))) { Close(reason); return; }
        _outbox.Complete();
    }

    public void CheckHeartbeat()
    {
        long now = Environment.TickCount64;
        if (IsClosing) return;
        if (now - Interlocked.Read(ref _lastSeen) >= _options.IdleTimeout.TotalMilliseconds)
        {
            Close("HeartbeatTimeout");
            return;
        }
        if (now - _lastPing >= _options.HeartbeatInterval.TotalMilliseconds)
        {
            _lastPing = now;
            Send(Packet.Event("Ping", new { }));
        }
    }

    public async Task RunAsync(Func<ClientSession, Packet, CancellationToken, Task> handle,
        ServerHello hello, CancellationToken serverToken)
    {
        using var linked = CancellationTokenSource.CreateLinkedTokenSource(_stop.Token, serverToken);
        CancellationToken ct = linked.Token;
        Stream stream = _client.GetStream();
        Task sendTask = Task.CompletedTask;
        try
        {
            if (_options.Certificate is { } cert)
            {
                var ssl = new SslStream(stream, false);
                stream = ssl;
                using var handshake = CancellationTokenSource.CreateLinkedTokenSource(ct);
                handshake.CancelAfter(TimeSpan.FromSeconds(8));
                await ssl.AuthenticateAsServerAsync(new SslServerAuthenticationOptions
                {
                    ServerCertificate = cert, ClientCertificateRequired = false
                }, handshake.Token);
            }
            Send(Packet.Event("Hello", hello));
            sendTask = SendLoopAsync(stream, ct);
            while (!ct.IsCancellationRequested && !IsClosing)
            {
                Packet? packet = await PacketCodec.ReadAsync(stream, ct, _options.FrameTimeout);
                if (packet is null) break;
                Interlocked.Exchange(ref _lastSeen, Environment.TickCount64);
                if (!_requests.Take("packets", 120, TimeSpan.FromSeconds(1)))
                {
                    Close("RateLimited");
                    break;
                }
                await handle(this, packet, ct);
            }
            // For graceful shutdown/logout, the writer owns the final close.
            if (IsClosing && !_stop.IsCancellationRequested) await sendTask;
        }
        catch (OperationCanceledException) { }
        catch (Exception ex) when (ex is IOException or SocketException or JsonException
            or AuthenticationException or ObjectDisposedException)
        {
            if (!IsClosing) _closeReason = ex is JsonException or InvalidDataException ? "BadFrame" : "NetworkError";
            _log.Write("SessionIoFailed", Id, code: ex.GetType().Name);
        }
        catch (Exception ex)
        { if (!IsClosing) _closeReason = "InternalError"; _log.Write("SessionFault", Id, code: ex.GetType().Name); }
        finally
        {
            Close(_closeReason);
            await sendTask;
            await stream.DisposeAsync();
        }
    }

    private async Task SendLoopAsync(Stream stream, CancellationToken ct)
    {
        try
        {
            await foreach (byte[] frame in _outbox.ReadAllAsync(ct))
            {
                using var deadline = CancellationTokenSource.CreateLinkedTokenSource(ct);
                deadline.CancelAfter(_options.WriteTimeout);
                await stream.WriteAsync(frame, deadline.Token);
            }
            Close(_closeReason);
        }
        catch (Exception ex) when (ex is IOException or SocketException or OperationCanceledException
            or ObjectDisposedException)
        { Close(IsClosing ? _closeReason : "WriteFailed"); }
    }
}
