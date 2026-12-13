using System.Collections.Concurrent;
using System.Net;
using System.Net.Sockets;
using ChessSever.Accounts;
using ChessSever.Game;
using ChessSever.Routing;
using Shared;
using Shared.Protocol;

namespace ChessSever.Networking;

public sealed class TcpGameServer
{
    private sealed class RunningSession(ClientSession session)
    {
        public ClientSession Session { get; } = session;
        public Task Task { get; set; } = Task.CompletedTask;
    }
    private readonly ServerOptions _options;
    private readonly PacketRouter _router;
    private readonly PasswordResetService _resets;
    private readonly GameCoordinator _games;
    private readonly ServerLog _log;
    private readonly TcpListener _listener;
    private readonly ConcurrentDictionary<string, RunningSession> _sessions = new();
    private readonly TaskCompletionSource<int> _started = new(TaskCreationOptions.RunContinuationsAsynchronously);
    public Task<int> Started => _started.Task;
    public int ConnectionCount => _sessions.Count;

    public TcpGameServer(ServerOptions options, PacketRouter router, PasswordResetService resets,
        GameCoordinator games, ServerLog log)
    {
        options.Validate();
        _options = options; _router = router; _resets = resets; _games = games; _log = log;
        _listener = new(options.Address, options.Port);
    }

    public async Task RunAsync(CancellationToken ct)
    {
        using var workers = CancellationTokenSource.CreateLinkedTokenSource(ct);
        Task maintenance = Task.CompletedTask;
        Task mail = Task.CompletedTask;
        try
        {
            _listener.Start();
            int port = ((IPEndPoint)_listener.LocalEndpoint).Port;
            maintenance = MaintainAsync(workers.Token);
            mail = _resets.RunMailWorkerAsync(workers.Token);
            _started.TrySetResult(port);
            _log.Write("Listening", code: $"{_options.Address}:{port};TLS={_options.Certificate is not null}");
            while (!ct.IsCancellationRequested)
            {
                TcpClient client = await _listener.AcceptTcpClientAsync(ct);
                if (_sessions.Count >= _options.MaxConnections) { client.Dispose(); continue; }
                var session = new ClientSession(client, _options, _log);
                var running = new RunningSession(session);
                _sessions[session.Id] = running;
                running.Task = ServeAsync(session, workers.Token);
            }
        }
        catch (OperationCanceledException) when (ct.IsCancellationRequested) { }
        catch (Exception ex)
        {
            _started.TrySetException(ex);
            throw;
        }
        finally
        {
            _listener.Stop();
            workers.Cancel();
            // Finish rooms before closing either player, so shutdown cannot become a forfeit.
            _games.AbortMatchesForShutdown();
            var snapshot = _sessions.Values.ToArray();
            foreach (var running in snapshot)
                running.Session.CloseAfterSending(Packet.Event("ServerShutdown", new
                {
                    message = "Máy chủ đang dừng. Vui lòng kết nối lại sau."
                }), "ServerShutdown");
            await Task.WhenAll(snapshot.Select(x => x.Task));
            await Task.WhenAll(maintenance, mail);
            await _games.Archive.FlushAsync();
            _started.TrySetCanceled();
            _log.Write("Stopped");
        }
    }

    private async Task ServeAsync(ClientSession session, CancellationToken ct)
    {
        _log.Write("Connected", session.Id);
        try
        {
            var hello = new ServerHello(session.Id, 1, PacketCodec.MaxBodyBytes, _games.RulesMode,
                _resets.MailMode, _options.Certificate is not null, (int)_options.HeartbeatInterval.TotalSeconds);
            // Each session owns its cancellation. Server shutdown explicitly closes all sessions.
            await session.RunAsync(_router.HandleAsync, hello, CancellationToken.None);
        }
        finally
        {
            string reason = ct.IsCancellationRequested ? "ServerShutdown" : session.CloseReason switch
            {
                "HeartbeatTimeout" => "HeartbeatTimeout",
                "Disconnected" or "NetworkError" or "WriteFailed" => "OpponentDisconnected",
                "InternalError" => "ServerError",
                _ => "OpponentLeft"
            };
            _games.Logout(session, reason);
            _sessions.TryRemove(session.Id, out _);
            _log.Write("Disconnected", session.Id, code: session.CloseReason);
        }
    }

    private async Task MaintainAsync(CancellationToken ct)
    {
        using var timer = new PeriodicTimer(TimeSpan.FromMilliseconds(Math.Min(250, _options.HeartbeatInterval.TotalMilliseconds)));
        try
        {
            while (await timer.WaitForNextTickAsync(ct))
            {
                foreach (var item in _sessions.Values) item.Session.CheckHeartbeat();
                _games.CheckTimeouts();
            }
        }
        catch (OperationCanceledException) when (ct.IsCancellationRequested) { }
    }
}
