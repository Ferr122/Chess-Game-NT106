using System.Collections.Concurrent;
using ChessSever.Networking;
using ChessSever.Services;
using Shared;
using Shared.Protocol;

namespace ChessSever.Game;

public sealed class GameCoordinator(IChessRules rules, TimeSpan readyTimeout, ServerLog log)
{
    // Lobby bookkeeping is short and synchronous. Room work uses a separate gate per game.
    // Never acquire a room gate while holding the lobby gate, or vice versa.
    private readonly object _lobby = new();
    private readonly Dictionary<string, ClientSession> _online = [];
    private readonly LinkedList<ClientSession> _queue = [];
    private readonly ConcurrentDictionary<string, GameRoom> _rooms = new();
    public string RulesMode => rules.Mode;
    public int RoomCount => _rooms.Count;
    public int OnlineCount { get { lock (_lobby) return _online.Count; } }

    public void Login(ClientSession session, UserInfo user)
    {
        lock (_lobby)
        {
            if (session.IsClosing) throw new ServiceException("DISCONNECTED", "Kết nối đã đóng.");
            if (session.User is not null) throw new ServiceException("ALREADY_LOGGED_IN", "Đã đăng nhập trên kết nối này.");
            if (_online.ContainsKey(user.Id))
                throw new ServiceException("ALREADY_ONLINE", "Tài khoản đang có một phiên hoạt động.");
            session.User = user;
            _online.Add(user.Id, session);
        }
    }

    public void Logout(ClientSession session, string reason = "OpponentLeft")
    {
        GameRoom? room;
        lock (_lobby)
        {
            if (session.QueueNode is { } node) { _queue.Remove(node); session.QueueNode = null; }
            if (session.User is { } user && _online.GetValueOrDefault(user.Id) == session)
                _online.Remove(user.Id);
            session.User = null;
            room = session.Room;
        }
        if (room is not null) Abort(room, reason);
    }

    public void Revoke(string userId)
    {
        ClientSession? session;
        lock (_lobby) session = _online.GetValueOrDefault(userId);
        if (session is null) return;
        Logout(session, "PasswordChanged");
        session.CloseAfterSending(Packet.Event("SessionRevoked", new
        {
            code = "PASSWORD_CHANGED", message = "Mật khẩu đã thay đổi. Đăng nhập lại bằng mật khẩu mới."
        }), "PasswordChanged");
    }

    public object FindMatch(ClientSession session)
    {
        lock (_lobby)
        {
            RequireUser(session);
            if (session.Room is not null) throw new ServiceException("IN_MATCH", "Bạn đang ở trong một trận.");
            if (session.QueueNode is not null) return new { queued = true };
            while (_queue.First is { } head)
            {
                _queue.RemoveFirst();
                var other = head.Value;
                other.QueueNode = null;
                if (other.IsClosing || other.User is null || other.Room is not null) continue;
                var room = new GameRoom(other, session, rules, DateTimeOffset.UtcNow + readyTimeout);
                other.Room = session.Room = room;
                other.LastMatch = session.LastMatch = null;
                _rooms[room.Id] = room;
                Broadcast(room, "MatchFound", room.Snapshot());
                log.Write("MatchFound", match: room.Id);
                return new { queued = false };
            }
            session.QueueNode = _queue.AddLast(session);
            return new { queued = true };
        }
    }

    public object CancelMatch(ClientSession session)
    {
        lock (_lobby)
        {
            RequireUser(session);
            if (session.Room is not null)
                throw new ServiceException("IN_MATCH", "Đã ghép trận. Có thể rời trận bằng Đầu hàng.");
            if (session.QueueNode is { } node) { _queue.Remove(node); session.QueueNode = null; }
            return new { queued = false };
        }
    }

    public MatchState Ready(ClientSession session, MatchRequest request)
    {
        var room = GetRoom(session, request.MatchId);
        lock (room.Gate)
        {
            EnsureMember(room, session);
            if (room.Status == "active") return room.Snapshot();
            if (room.Status != "awaitingReady" || DateTimeOffset.UtcNow >= room.ReadyDeadline)
                throw new ServiceException("MATCH_NOT_READY", "Đã hết thời gian xác nhận sẵn sàng.");
            bool already = session == room.White ? room.WhiteReady : room.BlackReady;
            if (!already)
            {
                if (session == room.White) room.WhiteReady = true; else room.BlackReady = true;
                room.Version++;
                if (room.WhiteReady && room.BlackReady) room.Status = "active";
                Broadcast(room, room.Status == "active" ? "MatchStarted" : "ReadyChanged", room.Snapshot());
            }
            return room.Snapshot();
        }
    }

    public MatchState Move(ClientSession session, MoveRequest request)
    {
        if (!ValidSquare(request.From) || !ValidSquare(request.To))
            throw new ServiceException("BAD_INPUT", "Ô cờ phải có dạng a1 đến h8.");
        var room = GetRoom(session, request.MatchId);
        lock (room.Gate)
        {
            EnsureMember(room, session);
            if (room.Status != "active") throw new ServiceException("MATCH_NOT_ACTIVE", "Trận chưa bắt đầu hoặc đã kết thúc.");
            if (request.ExpectedVersion != room.Version)
                throw new ServiceException("OUT_OF_SYNC", "Trạng thái đã thay đổi. Bấm Đồng bộ lại.");
            if ((session == room.White ? "white" : "black") != room.Position.SideToMove)
                throw new ServiceException("NOT_YOUR_TURN", "Chưa đến lượt của bạn.");
            MoveOutcome outcome = rules.TryMove(room.Position, request.From, request.To, request.Promotion);
            if (!outcome.Accepted)
                throw new ServiceException("INVALID_MOVE", outcome.Error ?? "Nước đi không hợp lệ.");
            room.Position = outcome.Position;
            room.Version++;
            Broadcast(room, "MoveApplied", room.Snapshot());
            log.Write("MoveApplied", session.Id, room.Id, $"version:{room.Version}");
            if (outcome.EndReason is not null)
            {
                string? winner = outcome.WinnerColor switch
                {
                    "white" => room.WhiteUser.Id, "black" => room.BlackUser.Id, _ => null
                };
                EndLocked(room, "finished", outcome.EndReason, winner);
            }
        }
        ReleaseEndedRoom(room);
        lock (room.Gate) return room.Snapshot();
    }

    public MatchState GetState(ClientSession session, MatchRequest request)
    {
        GameRoom? room;
        lock (_lobby)
        {
            RequireUser(session);
            room = session.Room;
            if (room is null && session.LastMatch is { } last && last.MatchId == request.MatchId) return last;
        }
        if (room is null || room.Id != request.MatchId)
            throw new ServiceException("NOT_IN_MATCH", "Bạn không thuộc trận này.");
        lock (room.Gate) { EnsureMember(room, session); return room.Snapshot(); }
    }

    public MatchState Resign(ClientSession session, MatchRequest request)
    {
        var room = GetRoom(session, request.MatchId);
        MatchState state;
        lock (room.Gate)
        {
            EnsureMember(room, session);
            if (room.Status is "active" or "awaitingReady")
                EndLocked(room, room.Status == "active" ? "finished" : "aborted", "Resigned",
                    room.Status == "active" ? (session == room.White ? room.BlackUser.Id : room.WhiteUser.Id) : null);
            state = room.Snapshot();
        }
        ReleaseEndedRoom(room);
        return state;
    }

    public object Chat(ClientSession session, ChatRequest request)
    {
        if (string.IsNullOrWhiteSpace(request.Text) || request.Text.Length > 500)
            throw new ServiceException("BAD_INPUT", "Tin nhắn phải dài 1–500 ký tự.");
        var room = GetRoom(session, request.MatchId);
        lock (room.Gate)
        {
            EnsureMember(room, session);
            if (room.Status is not ("active" or "awaitingReady"))
                throw new ServiceException("MATCH_NOT_ACTIVE", "Trận đã kết thúc.");
            Broadcast(room, "ChatReceived", new { matchId = room.Id, sender = session.User, text = request.Text });
        }
        return new { };
    }

    public void CheckReadyTimeouts()
    {
        foreach (var room in _rooms.Values)
        {
            lock (room.Gate)
            {
                if (room.Status == "awaitingReady" && DateTimeOffset.UtcNow >= room.ReadyDeadline)
                    EndLocked(room, "aborted", "ReadyTimeout", null);
            }
            ReleaseEndedRoom(room);
        }
    }

    private void Abort(GameRoom room, string reason)
    {
        lock (room.Gate)
        {
            if (room.Status is "active" or "awaitingReady")
                EndLocked(room, "aborted", reason, null);
        }
        ReleaseEndedRoom(room);
    }

    private void EndLocked(GameRoom room, string status, string reason, string? winnerId)
    {
        room.Status = status;
        room.EndReason = reason;
        room.WinnerId = winnerId;
        room.Version++;
        Broadcast(room, "MatchEnded", room.Snapshot());
        log.Write("MatchEnded", match: room.Id, code: reason);
    }

    private void ReleaseEndedRoom(GameRoom room)
    {
        MatchState state;
        lock (room.Gate)
        {
            if (room.Status is not ("finished" or "aborted")) return;
            state = room.Snapshot();
        }
        lock (_lobby)
        {
            foreach (var session in new[] { room.White, room.Black })
            {
                if (session.Room != room) continue;
                session.LastMatch = state;
                session.Room = null;
            }
            _rooms.TryRemove(room.Id, out _);
        }
    }

    private GameRoom GetRoom(ClientSession session, string matchId)
    {
        lock (_lobby)
        {
            RequireUser(session);
            if (session.Room is not { } room || room.Id != matchId)
                throw new ServiceException("NOT_IN_MATCH", "Bạn không thuộc trận này.");
            return room;
        }
    }

    private static void RequireUser(ClientSession session)
    {
        if (session.IsClosing || session.User is null)
            throw new ServiceException("AUTH_REQUIRED", "Bạn cần đăng nhập trước.");
    }

    private static void EnsureMember(GameRoom room, ClientSession session)
    {
        RequireUser(session);
        if (session != room.White && session != room.Black)
            throw new ServiceException("NOT_IN_MATCH", "Bạn không thuộc trận này.");
    }

    private static bool ValidSquare(string? square) => square is { Length: 2 }
        && square[0] is >= 'a' and <= 'h' && square[1] is >= '1' and <= '8';

    private static void Broadcast(GameRoom room, string type, object data)
    {
        Packet packet = Packet.Event(type, data);
        room.White.Send(packet);
        room.Black.Send(packet);
    }
}
