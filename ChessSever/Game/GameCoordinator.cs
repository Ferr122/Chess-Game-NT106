using System.Collections.Concurrent;
using ChessSever.Networking;
using ChessSever.Database;
using ChessSever.Services;
using Shared;
using Shared.Protocol;

namespace ChessSever.Game;

public sealed partial class GameCoordinator(IChessRules? rules, TimeSpan readyTimeout, ServerLog log, ChessDatabase? database = null,
    TimeSpan? reconnectGrace = null, TimeProvider? clock = null, string? engine = null)
{
    private readonly TimeProvider _time = clock ?? TimeProvider.System;
    private readonly TimeSpan _grace = reconnectGrace ?? TimeSpan.FromSeconds(30);
    public GameArchive Archive { get; } = new(database, log);
    // Lobby bookkeeping is short and synchronous. Room work uses a separate gate per game.
    // Never acquire a room gate while holding the lobby gate. Seat replacement locks room then lobby.
    private readonly object _lobby = new();
    private readonly Dictionary<string, ClientSession> _online = [];
    private readonly LinkedList<ClientSession> _queue = [];
    private sealed record WaitingRoom(ClientSession Host, string Color, long Created, ClientSession? Guest);
    private readonly Dictionary<string, WaitingRoom> _invites = [];
    private readonly ConcurrentDictionary<string, GameRoom> _rooms = new();
    private volatile bool _stopping;
    public string RulesMode => rules?.Mode ?? "Unavailable";
    public bool RulesAvailable => rules != null;
    private IChessRules RequireRules() => rules ?? throw new ServiceException("RULES_UNAVAILABLE",
        "Máy chủ chưa có luật cờ. Hiện chưa thể tạo ván mới.");
    public int RoomCount => _rooms.Count;
    public int OnlineCount { get { lock (_lobby) return _online.Values.Count(s => !s.IsClosing); } }

    public void Login(ClientSession session, UserInfo user)
    {
        lock (_lobby)
        {
            if (_stopping) throw new ServiceException("SERVER_BUSY", "Máy chủ đang dừng.");
            if (session.IsClosing) throw new ServiceException("DISCONNECTED", "Kết nối đã đóng.");
            if (session.User is not null) throw new ServiceException("ALREADY_LOGGED_IN", "Đã đăng nhập trên kết nối này.");
            if (_online.ContainsKey(user.Id))
                throw new ServiceException("ALREADY_ONLINE", "Tài khoản đang có một phiên hoạt động.");
            session.User = user;
            _online.Add(user.Id, session);
            log.Write("PlayerOnline", session.Id, code: user.Username);
        }
    }

    public void Logout(ClientSession session, string reason = "OpponentLeft")
    {
        GameRoom? room;
        lock (_lobby) room = session.Room;
        if (room != null && reason is "OpponentDisconnected" or "HeartbeatTimeout")
        {
            lock (room.Gate)
            {
                if (!_stopping && room.Status == "active" && (room.White == session || room.Black == session))
                {
                    session.ResumeUntil = Environment.TickCount64 + (long)_grace.TotalMilliseconds;
                    session.DepartureReason = reason;
                    var other = room.White == session ? room.Black : room.White;
                    other?.Send(Packet.Event("OpponentConnection", new OpponentConnection(room.Id, SecondsLeft(session))));
                    log.Write("ReconnectPending", session.Id, room.Id);
                    return;
                }
            }
        }
        lock (_lobby)
        {
            CloseIncoming(session, "disconnected");
            StopWaiting(session, "disconnected");
            if (session.User is { } user && _online.GetValueOrDefault(user.Id) == session)
                _online.Remove(user.Id);
            session.User = null;
            room = session.Room;
        }
        StopWatching(session);
        if (room is not null) EndForDeparture(room, session, reason);
    }

    private static int SecondsLeft(ClientSession? player) => player?.ResumeUntil is long end
        ? Math.Max(0, (int)Math.Ceiling((end - Environment.TickCount64) / 1000.0)) : 0;

    public void Resume(ClientSession session, Packet packet, ResumeRequest request)
    {
        static ServiceException Unavailable() => new("RESUME_UNAVAILABLE", "Không thể khôi phục ván này. Hãy đăng nhập lại.");
        if (string.IsNullOrEmpty(request.MatchId) || !_rooms.TryGetValue(request.MatchId, out var room)) throw Unavailable();
        lock (room.Gate)
        {
            if (_stopping || room.Status != "active" || CheckClockLocked(room)) throw Unavailable();
            bool white = request.Key == room.WhiteKey;
            if (!white && request.Key != room.BlackKey) throw Unavailable();
            var old = white ? room.White : room.Black;
            var other = white ? room.Black : room.White;
            if (old == null) throw Unavailable();
            if (old.ResumeUntil == null) throw new ServiceException("RESUME_PENDING", "Đang chờ đóng kết nối cũ.");
            if (room.Practice) request = request with { KnownPly = 0 };
            if (SecondsLeft(old) == 0 || request.KnownPly < 0 || request.KnownPly > room.Moves.Count) throw Unavailable();
            lock (_lobby)
            {
                if (session.User != null || session.IsClosing || old.User is not { } user || _online.GetValueOrDefault(user.Id) != old)
                    throw Unavailable();
                session.User = user;
                session.Rating = old.Rating;
                session.Room = room;
                _online[user.Id] = session;
                if (white) room.White = session; else room.Black = session;
                old.User = null;
                old.Room = null;
            }
            // Queue the missing history before the snapshot and before any subsequent live moves.
            for (int i = request.KnownPly; i < room.Moves.Count; i += 40)
                session.Send(Packet.Event("ResumeMoves", room.Moves.GetRange(i, Math.Min(40, room.Moves.Count - i))));
            session.Send(Packet.Reply(packet, new ResumeResult(room.Snapshot(), SecondsLeft(other))));
            other?.Send(Packet.Event("OpponentConnection", new OpponentConnection(room.Id, 0)));
            log.Write("MatchResumed", session.Id, room.Id);
        }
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

    internal PlayerStatus[] Players()
    {
        lock (_lobby) return _online.Values.Where(s => !s.IsClosing).Select(s => new PlayerStatus(s.User!,
            s.Room != null ? "Trong ván" : s.Watching != null ? "Đang xem" : s.QueueNode != null ? "Đang tìm đối thủ" :
            s.Invite != null ? "Chờ trong phòng" : "Ở sảnh", null)).ToArray();
    }

    internal string StatusOf(string username)
    {
        lock (_lobby)
        {
            var session = _online.Values.FirstOrDefault(s => !s.IsClosing &&
                string.Equals(s.User?.Username, username, StringComparison.OrdinalIgnoreCase));
            return session is null ? "offline" : session.Room != null ? "playing" : "online";
        }
    }

    internal void FriendChanged(string id)
    {
        lock (_lobby) _online.GetValueOrDefault(id)?.Send(Packet.Event("FriendChanged", new { }));
    }

    internal UserInfo AvatarChanged(ClientSession session, string avatar)
    {
        lock (_lobby)
        {
            RequireUser(session);
            return session.User = session.User! with { Avatar = avatar };
        }
    }

    internal int ActiveCount
    {
        get
        {
            int count = 0;
            foreach (var room in _rooms.Values) lock (room.Gate) if (room.Status == "active") count++;
            return count;
        }
    }

    internal bool NotifyPlayer(string id, string message)
    {
        lock (_lobby) return _online.GetValueOrDefault(id)?.Send(Packet.Event("ModeratorNotice", message)) == true;
    }

    private void RequireAvailable(ClientSession session, bool watching = false)
    {
        RequireUser(session);
        if (!watching) RequireRules();
        if (_stopping) throw new ServiceException("SERVER_BUSY", "Máy chủ đang dừng.");
        if (session.Room != null) throw new ServiceException("IN_MATCH", "Bạn đang ở trong một trận.");
        if (session.Watching != null) throw new ServiceException("WATCHING", "Hãy rời ván đang xem trước.");
        if (session.QueueNode != null || session.Invite != null)
            throw new ServiceException("ALREADY_WAITING", "Hãy hủy tìm trận hoặc đóng phòng đang chờ trước.");
    }

    private void CloseIncoming(ClientSession guest, string reason)
    {
        if (guest.IncomingInvite is { } code) StopWaiting(_invites[code].Host, reason);
    }

    private void StopWaiting(ClientSession session, string? reason = "cancelled")
    {
        if (session.QueueNode is { } node) _queue.Remove(node);
        if (session.Invite is { } code && _invites.Remove(code, out var room) && room.Guest is { } guest)
        {
            guest.IncomingInvite = null;
            if (reason != null)
            {
                var closed = Packet.Event("GameInviteClosed", new GameInviteClosed(code, reason));
                session.Send(closed);
                guest.Send(closed);
            }
        }
        session.QueueNode = null;
        session.Invite = null;
    }

    public RoomCode CreateRoom(ClientSession host, CreateRoomRequest request, string? friend = null)
    {
        if (request.Color is not ("white" or "black" or "random"))
            throw new ServiceException("BAD_INPUT", "Màu quân không hợp lệ.");
        lock (_lobby)
        {
            RequireAvailable(host);
            ClientSession? guest = null;
            if (friend != null)
            {
                guest = _online.Values.FirstOrDefault(s => s.User?.Username == friend && !s.IsClosing);
                if (guest == null) throw new ServiceException("FRIEND_OFFLINE", "Bạn của bạn đang ngoại tuyến.");
                if (guest == host || guest.Room != null || guest.Watching != null || guest.QueueNode != null ||
                    guest.Invite != null || guest.IncomingInvite != null)
                    throw new ServiceException("FRIEND_BUSY", "Người chơi đang bận. Hãy mời lại sau.");
            }
            CloseIncoming(host, "busy");
            string code;
            do { code = System.Security.Cryptography.RandomNumberGenerator.GetString("ABCDEFGHJKLMNPQRSTUVWXYZ23456789", 6); }
            while (_invites.ContainsKey(code));
            host.Invite = code;
            _invites.Add(code, new(host, request.Color, _time.GetTimestamp(), guest));
            if (guest != null)
            {
                guest.IncomingInvite = code;
                var invitation = Packet.Event("GameInvite", new GameInvite(code, host.User!.Username, guest.User!.Username));
                // Queue the host's notification before the guest can respond.
                if (!host.Send(invitation) || !guest.Send(invitation))
                {
                    StopWaiting(host, "disconnected");
                    throw new ServiceException("FRIEND_OFFLINE", "Không thể gửi lời mời lúc này.");
                }
            }
            return new(code);
        }
    }

    public object DeclineInvite(ClientSession guest, RoomCode request)
    {
        lock (_lobby)
        {
            RequireUser(guest);
            if (guest.IncomingInvite == null || guest.IncomingInvite != request.Code)
                throw new ServiceException("NO_ROOM", "Lời mời không còn hiệu lực.");
            CloseIncoming(guest, "declined");
            return new { };
        }
    }

    internal void FriendshipRemoved(string first, string second)
    {
        lock (_lobby)
        {
            if (!_online.TryGetValue(first, out var a) || !_online.TryGetValue(second, out var b)) return;
            if (a.Invite != null && a.Invite == b.IncomingInvite) StopWaiting(a, "cancelled");
            if (b.Invite != null && b.Invite == a.IncomingInvite) StopWaiting(b, "cancelled");
        }
    }

    public object JoinRoom(ClientSession guest, RoomCode request)
    {
        lock (_lobby)
        {
            RequireAvailable(guest);
            var code = request.Code?.Trim().ToUpperInvariant();
            if (code is not { Length: 6 } || !_invites.TryGetValue(code, out var entry) || entry.Host.IsClosing
                || (entry.Guest != null && entry.Guest != guest)
                || _time.GetElapsedTime(entry.Created) >= TimeSpan.FromMinutes(5))
                throw new ServiceException("NO_ROOM", "Mã phòng không đúng, đã hết hạn hoặc phòng đã đủ người.");
            StopWaiting(entry.Host, reason: null);
            bool hostWhite = entry.Color == "white" || (entry.Color == "random" && Random.Shared.Next(2) == 0);
            if (hostWhite) Pair(entry.Host, guest, "private"); else Pair(guest, entry.Host, "private");
            return new { queued = false };
        }
    }

    public async Task<object> FindMatchAsync(ClientSession session, FindMatchRequest request, CancellationToken ct)
    {
        if (request.Mode is not ("ranked" or "casual")) throw new ServiceException("BAD_INPUT", "Loại trận không hợp lệ.");
        RequireUser(session);
        RequireRules();
        int rating = 1200;
        if (database != null)
        {
            string id = session.User!.Id;
            await Archive.FlushAsync().WaitAsync(ct);
            rating = await database.RatingAsync(id, ct);
        }
        lock (_lobby)
        {
            if (session.QueueNode != null && session.QueueMode == request.Mode) return new { queued = true };
            RequireAvailable(session);
            CloseIncoming(session, "busy");
            session.QueueMode = request.Mode;
            session.WaitingSince = _time.GetTimestamp();
            session.Rating = rating;
            session.QueueNode = _queue.AddLast(session);
            MatchWaiting();
            return new { queued = session.QueueNode != null };
        }
    }

    // Called with the lobby lock, including on the maintenance tick so a quiet queue still progresses.
    private void MatchWaiting()
    {
        if (_queue.Count < 2 || _stopping) return;
        foreach (var first in _queue.ToArray())
        {
            if (first.QueueNode == null || first.IsClosing) continue;
            int range = _time.GetElapsedTime(first.WaitingSince).TotalSeconds switch
            {
                < 10 => 50, < 20 => 100, < 30 => 200, < 45 => 400, _ => int.MaxValue
            };
            var candidates = _queue.Where(p => p != first && !p.IsClosing && p.QueueMode == first.QueueMode);
            bool ranked = first.QueueMode == "ranked";
            var next = ranked ? candidates.MinBy(p => Math.Abs(p.Rating - first.Rating)) : candidates.FirstOrDefault();
            if (next == null || (ranked && Math.Abs(next.Rating - first.Rating) > range)) continue;
            StopWaiting(first);
            StopWaiting(next);
            Pair(first, next, first.QueueMode);
        }
    }

    private void Pair(ClientSession? white, ClientSession? black, string mode, int level = 0)
    {
        var room = new GameRoom(white, black, RequireRules(), DateTimeOffset.UtcNow + readyTimeout, mode, _time, level)
            { WhiteReady = white == null, BlackReady = black == null };
        foreach (var player in new[] { white, black })
        {
            if (player == null) continue;
            CloseIncoming(player, "busy");
            player.Room = room;
            player.LastMatch = null;
            player.Rematch = null;
        }
        _rooms[room.Id] = room;
        Broadcast(room, "MatchFound", room.Snapshot());
        log.Write("MatchFound", match: room.Id);
    }

    public async Task<object> RematchAsync(ClientSession session, MatchRequest request, CancellationToken ct)
    {
        RequireUser(session);
        RequireRules();
        if (database != null && session.LastMatch?.Mode is "ranked" or "casual")
        {
            string id = session.User!.Id;
            await Archive.FlushAsync().WaitAsync(ct);
            session.Rating = await database.RatingAsync(id, ct);
        }
        lock (_lobby)
        {
            RequireUser(session);
            var last = session.LastMatch;
            if (last?.Mode == "practice" && last.MatchId == request.MatchId)
            {
                StartPractice(session, new(last.White.UserId == session.User!.Id ? "black" : "white", last.Level));
                return new { pending = false };
            }
            if (_stopping || last is null || last.MatchId != request.MatchId || session.QueueNode != null || session.Invite != null ||
                !_online.TryGetValue(last.White.UserId == session.User!.Id ? last.Black.UserId : last.White.UserId, out var other)
                || session.Watching != null || other.Watching != null || other.IsClosing || other.LastMatch?.MatchId != last.MatchId || other.QueueNode != null || other.Invite != null)
                throw new ServiceException("NO_REMATCH", "Đối thủ không còn sẵn sàng.");
            session.Rematch = last.MatchId;
            if (other.Rematch == last.MatchId)
            {
                if (session.User.Id == last.Black.UserId) Pair(session, other, last.Mode); else Pair(other, session, last.Mode);
                return new { pending = false };
            }
            other.Send(Packet.Event("RematchOffered", request));
            return new { pending = true };
        }
    }

    public MatchState Draw(ClientSession session, MatchRequest request, string type)
    {
        var room = GetRoom(session, request.MatchId);
        MatchState state;
        lock (room.Gate)
        {
            EnsureMember(room, session);
            if (CheckClockLocked(room)) return room.Snapshot();
            bool offer = type == "OfferDraw";
            if (room.Practice || room.Status != "active" || offer != (room.DrawOfferedBy is null) || room.DrawOfferedBy == session.User!.Id)
                throw new ServiceException("INVALID_OFFER", "Đề nghị hòa không còn hợp lệ.");
            room.DrawOfferedBy = offer ? session.User.Id : null;
            if (type == "AcceptDraw") EndLocked(room, "finished", "Agreement", null);
            else { room.Version++; Broadcast(room, "DrawChanged", room.Snapshot()); }
            state = room.Snapshot();
        }
        ReleaseEndedRoom(room);
        return state;
    }

    public object CancelMatch(ClientSession session)
    {
        lock (_lobby)
        {
            RequireUser(session);
            if (session.Room is not null)
                throw new ServiceException("IN_MATCH", "Đã ghép trận. Có thể rời trận bằng Đầu hàng.");
            StopWaiting(session);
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
                if (room.WhiteReady && room.BlackReady)
                {
                    room.Start();
                    int seconds = (int)Math.Ceiling(_grace.TotalSeconds);
                    room.White?.Send(Packet.Event("ResumeTicket", new ResumeTicket(room.Id, room.WhiteKey, seconds)));
                    room.Black?.Send(Packet.Event("ResumeTicket", new ResumeTicket(room.Id, room.BlackKey, seconds)));
                }
                Broadcast(room, room.Status == "active" ? "MatchStarted" : "ReadyChanged", room.Snapshot());
                ScheduleComputerLocked(room);
            }
            return room.Snapshot();
        }
    }

    public MatchState Move(ClientSession session, MoveRequest request)
    {
        if (!ValidSquare(request.From) || !ValidSquare(request.To))
            throw new ServiceException("BAD_INPUT", "Ô cờ phải có dạng a1 đến h8.");
        var room = GetRoom(session, request.MatchId);
        MatchState state;
        lock (room.Gate)
        {
            EnsureMember(room, session);
            if (!CheckClockLocked(room))
            {
                if (room.Status != "active") throw new ServiceException("MATCH_NOT_ACTIVE", "Trận chưa bắt đầu hoặc đã kết thúc.");
                if (request.ExpectedVersion != room.Version)
                    throw new ServiceException("OUT_OF_SYNC", "Trạng thái đã thay đổi. Bấm Đồng bộ lại.");
                if ((session == room.White ? "white" : "black") != room.Position.SideToMove)
                    throw new ServiceException("NOT_YOUR_TURN", "Chưa đến lượt của bạn.");
                ApplyMoveLocked(room, request, session.Id);
                ScheduleComputerLocked(room);
            }
            // A queued reply by the opponent may run as soon as we release the room lock.
            state = room.Snapshot();
        }
        ReleaseEndedRoom(room);
        return state;
    }

    private void ApplyMoveLocked(GameRoom room, MoveRequest request, string sessionId)
    {
        MoveOutcome outcome = RequireRules().TryMove(room.Position, request.From, request.To, request.Promotion);
        if (!outcome.Accepted) throw new ServiceException("INVALID_MOVE", outcome.Error ?? "Nước đi không hợp lệ.");
        room.Record(request, outcome);
        room.Version++;
        Broadcast(room, "MoveApplied", room.Snapshot());
        log.Write("MoveApplied", sessionId, room.Id, $"version:{room.Version}");
        if (outcome.EndReason is null) { UpdateViewersLocked(room); return; }
        string? winner = outcome.WinnerColor switch
        {
            "white" => room.WhiteUser.Id, "black" => room.BlackUser.Id, _ => null
        };
        EndLocked(room, "finished", outcome.EndReason, winner);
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
            if (CheckClockLocked(room)) return room.Snapshot();
            if (room.Status is "active" or "awaitingReady")
                EndLocked(room, room.Status == "active" ? "finished" : "aborted", "Resigned",
                    room.Status == "active" ? (session == room.White ? room.BlackUser.Id : room.WhiteUser.Id) : null);
            state = room.Snapshot();
        }
        ReleaseEndedRoom(room);
        return state;
    }

    public void ValidateChat(ClientSession session, ChatRequest request, bool lobby)
    {
        if (string.IsNullOrWhiteSpace(request.Text) || request.Text.Length > 500)
            throw new ServiceException("BAD_INPUT", "Tin nhắn phải dài 1-500 ký tự.");
        if (!lobby)
        {
            if (GetRoom(session, request.MatchId).Practice) throw new ServiceException("NO_CHAT", "Không thể gửi tin nhắn cho máy.");
            return;
        }
        RequireUser(session);
        if (session.Room != null) throw new ServiceException("IN_MATCH", "Bạn đang thi đấu.");
    }

    public object Chat(ClientSession session, ChatRequest request, bool lobby)
    {
        if (lobby)
        {
            lock (_lobby)
            {
                ValidateChat(session, request, true);
                var message = Packet.Event("LobbyMessage", new { sender = session.User, text = request.Text });
                foreach (var peer in _online.Values) if (peer.Room == null) peer.Send(message);
            }
            return new { };
        }
        var room = GetRoom(session, request.MatchId);
        lock (room.Gate)
        {
            EnsureMember(room, session);
            if (room.Status is not ("active" or "awaitingReady"))
                throw new ServiceException("MATCH_NOT_ACTIVE", "Trận đã kết thúc.");
            room.Chats.Add((session.User!.Id, request.Text, DateTimeOffset.UtcNow));
            Broadcast(room, "ChatReceived", new { matchId = room.Id, sender = session.User, text = request.Text });
        }
        return new { };
    }

    public void CheckTimeouts()
    {
        lock (_lobby)
        {
            foreach (var entry in _invites.Values.Where(i => _time.GetElapsedTime(i.Created) >= TimeSpan.FromMinutes(5)).ToArray())
            {
                StopWaiting(entry.Host, "expired");
                if (entry.Guest == null) entry.Host.Send(Packet.Event("RoomExpired", new { }));
            }
            MatchWaiting();
        }
        foreach (var room in _rooms.Values)
        {
            lock (room.Gate)
            {
                if (room.Status == "awaitingReady" && DateTimeOffset.UtcNow >= room.ReadyDeadline)
                    EndLocked(room, "aborted", "ReadyTimeout", null);
                if (room.Status == "active" && !CheckClockLocked(room))
                {
                    long now = Environment.TickCount64;
                    var expired = room.White?.ResumeUntil <= now ? room.White : room.Black?.ResumeUntil <= now ? room.Black : null;
                    if (expired != null) FinishDepartureLocked(room, expired, expired.DepartureReason);
                }
            }
            ReleaseEndedRoom(room);
        }
    }

    public void AbortMatchesForShutdown()
    {
        lock (_lobby) _stopping = true;
        foreach (var room in _rooms.Values)
        {
            lock (room.Gate) EndLocked(room, "aborted", "ServerShutdown", null);
            ReleaseEndedRoom(room);
        }
    }

    private void EndForDeparture(GameRoom room, ClientSession departing, string reason)
    {
        lock (room.Gate)
        {
            if (departing == room.White || departing == room.Black) FinishDepartureLocked(room, departing, reason);
        }
        ReleaseEndedRoom(room);
    }

    private void FinishDepartureLocked(GameRoom room, ClientSession departing, string reason)
    {
        if (CheckClockLocked(room)) return;
        var opponent = departing == room.White ? room.Black : room.White;
        bool forfeit = !_stopping && room.Status == "active" && reason is not ("ServerShutdown" or "ServerError")
            && (room.Practice || (opponent?.User is not null && (!opponent.IsClosing || reason == "OpponentLeft")));
        string? winner = forfeit ? (departing == room.White ? room.BlackUser.Id : room.WhiteUser.Id) : null;
        EndLocked(room, forfeit ? "finished" : "aborted", reason, winner);
    }

    private bool CheckClockLocked(GameRoom room)
    {
        if (!room.FlagFell || _stopping) return false;
        bool whiteWins = room.Position.SideToMove == "black";
        bool canMate = RequireRules().CanMate(room.Position, whiteWins);
        string? winner = canMate ? (whiteWins ? room.WhiteUser.Id : room.BlackUser.Id) : null;
        EndLocked(room, "finished", canMate ? "Timeout" : "TimeoutDraw", winner);
        ReleaseEndedRoom(room);
        return true;
    }

    private void EndLocked(GameRoom room, string status, string reason, string? winnerId)
    {
        if (room.Status is "finished" or "aborted") return;
        room.Search?.Cancel();
        room.StopClock();
        room.DrawOfferedBy = null;
        room.Status = status;
        room.EndReason = reason;
        room.WinnerId = winnerId;
        room.Version++;
        Archive.Record(room);
        Broadcast(room, "MatchEnded", room.Snapshot());
        UpdateViewersLocked(room);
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
                if (session?.Room != room) continue;
                if (session.ResumeUntil != null && session.User is { } user)
                {
                    _online.Remove(user.Id);
                    session.User = null;
                }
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
        room.White?.Send(packet);
        room.Black?.Send(packet);
    }
}
