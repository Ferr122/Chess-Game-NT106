using System.Net.Sockets;
using System.Security.Authentication;
using Shared;
using Shared.Networking;
using Shared.Protocol;

namespace ChessClient;

public sealed partial class MainForm
{
    private sealed record Endpoint(string Host, int Port, bool Tls, string Pin);
    private Endpoint? _endpoint;
    private ResumeTicket? _ticket;
    private CancellationTokenSource? _reconnecting;
    private long _retryUntil, _opponentUntil;
    private readonly Label _networkStatus = new() { AutoSize = true, ForeColor = Color.Coral, Visible = false };

    private async Task<ChessConnection> OpenConnectionAsync(CancellationToken ct, List<Packet>? buffered = null)
    {
        var endpoint = _endpoint!;
        var connection = await ChessConnection.ConnectAsync(endpoint.Host, endpoint.Port, endpoint.Tls, ct, endpoint.Pin);
        connection.EventReceived += packet => Ui(() =>
        {
            if (connection == _connection) HandleEvent(packet);
            else if (buffered != null && connection.IsConnected) buffered.Add(packet);
        });
        connection.Disconnected += reason => Ui(() =>
        {
            if (_connection != connection) return;
            _connection = null;
            _latency.Text = "";
            if (_user != null) Play(Cue.Offline);
            _ = connection.DisposeAsync();
            if (_match is { Status: "active" } match && _ticket is { } ticket && ticket.MatchId == match.MatchId)
                _ = ReconnectAsync(ticket);
            else ShowDisconnected(reason);
        });
        return connection;
    }

    private void ShowDisconnected(string reason)
    {
        ClearRecovery();
        _readyTimer.Stop();
        _clockTimer.Stop();
        _user = null;
        _match = null;
        CancelPremove();
        _selectedIndex = null;
        SwitchView(_authView);
        _authStatus.ForeColor = Color.Coral;
        _authStatus.Text = reason;
    }

    private void ClearRecovery()
    {
        _ticket = null;
        _opponentUntil = 0;
        _networkStatus.Visible = false;
    }

    private void SetOpponentStatus(int seconds)
    {
        _opponentUntil = seconds > 0 ? Environment.TickCount64 + seconds * 1000L : 0;
        UpdateNetworkStatus();
    }

    private void UpdateNetworkStatus()
    {
        bool retrying = _reconnecting != null;
        long deadline = retrying ? _retryUntil : _opponentUntil;
        _networkStatus.Visible = deadline != 0;
        if (deadline == 0) return;
        int seconds = Math.Max(0, (int)Math.Ceiling((deadline - Environment.TickCount64) / 1000.0));
        _networkStatus.Text = retrying ? $"Đang kết nối lại • {seconds} giây" : $"Đối thủ mất kết nối • {seconds} giây";
    }

    private void AppendMove(PlayedMove move)
    {
        if (move.Ply != _moveList.Items.Count + 1) return;
        TrackCapture(move);
        _played.Add(move);
        _moveList.Items.Add($"{(move.Ply+1)/2}{(move.Ply%2 == 1 ? "." : "...")} {move.San}   {move.Uci}");
        _moveList.TopIndex = _moveList.Items.Count - 1;
    }

    private async Task ReconnectAsync(ResumeTicket ticket)
    {
        using var deadline = new CancellationTokenSource(TimeSpan.FromSeconds(ticket.GraceSeconds));
        _reconnecting = deadline;
        _retryUntil = Environment.TickCount64 + ticket.GraceSeconds * 1000L;
        _gameView.Enabled = false;
        CancelPremove();
        _selectedIndex = null;
        RefreshSquareColors();
        UpdateNetworkStatus();
        AddMessage("Mất kết nối. Đồng hồ vẫn chạy.");
        string error = "Không kết nối lại được. Đăng nhập để xem lịch sử đấu.";
        try
        {
            while (!deadline.IsCancellationRequested)
            {
                ChessConnection? candidate = null;
                using var attempt = CancellationTokenSource.CreateLinkedTokenSource(deadline.Token);
                attempt.CancelAfter(TimeSpan.FromSeconds(4));
                try
                {
                    // Queue events on the UI thread until the resume reply establishes ownership.
                    List<Packet> buffered = [];
                    candidate = await OpenConnectionAsync(attempt.Token, buffered);
                    attempt.Token.ThrowIfCancellationRequested();
                    candidate.Start();
                    var request = new ResumeRequest(ticket.MatchId, ticket.Key, _moveList.Items.Count);
                    var reply = await candidate.RequestAsync("Resume", request, attempt.Token);
                    deadline.Token.ThrowIfCancellationRequested();
                    if (reply.Ok == true && candidate.IsConnected)
                    {
                        var result = reply.Read<ResumeResult>();
                        if (result.State.Mode == "practice") ResetMoves();
                        foreach (var page in buffered.Where(e => e.Type == "ResumeMoves"))
                            foreach (var move in page.Read<PlayedMove[]>())
                            {
                                AppendMove(move);
                                _currentBoard = move.Board;
                            }
                        if (_moveList.Items.Count != result.State.Ply) throw new IOException("Thiếu nước đi.");
                        _connection = candidate;
                        candidate = null;
                        _reconnecting = null;
                        SetOpponentStatus(result.OpponentSecondsLeft);
                        ApplyState(result.State, trackMove: false);
                        Play(Cue.Online);
                        AddMessage("Đã kết nối lại và đồng bộ ván cờ.");
                        foreach (var ev in buffered.Where(e => e.Type != "ResumeMoves")) HandleEvent(ev);
                        buffered.Clear();
                        return;
                    }
                    if (reply.Ok != true && reply.Code != "RESUME_PENDING")
                    {
                        error = reply.Message ?? error;
                        break;
                    }
                }
                catch (AuthenticationException) { error = "Không xác thực được máy chủ."; break; }
                catch (Exception e) when (e is SocketException or IOException or TimeoutException or OperationCanceledException or ObjectDisposedException)
                { /* A reconnect may race with the old socket closing. */ }
                finally { if (candidate != null) await candidate.DisposeAsync(); }
                await Task.Delay(750, deadline.Token);
            }
        }
        catch (OperationCanceledException) when (deadline.IsCancellationRequested) { }
        finally
        {
            _reconnecting = null;
            if (!IsDisposed && !Disposing) _gameView.Enabled = true;
        }
        if (!IsDisposed && !Disposing) ShowDisconnected(error);
    }
}
