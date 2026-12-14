using System.Text.Json;
using ChessSever.Accounts;
using ChessSever.Database;
using ChessSever.Game;
using ChessSever.Networking;
using ChessSever.Services;
using Shared;
using Shared.Protocol;
using SkiaSharp;

namespace ChessSever.Routing;

public sealed class PacketRouter(IAccountStore store, AccountService accounts, EmailCodeService codes,
    GameCoordinator games, ServerLog log, ChessAI? ai = null, string? engine = null)
{
    private readonly ChatFilter _filter = new(ai ?? new(), store as ChessDatabase, log);
    internal ChatFilter Filter => _filter;
    private readonly ReviewService _reviews = new(engine, ai ?? new(), store as ChessDatabase, log);
    // Bounded authentication concurrency protects game/heartbeat handling from password-hash bursts.
    // Serializing login/reset also makes session revocation atomic with respect to new logins.
    private readonly SemaphoreSlim _accountGate = new(1, 1);
    // Keep the friendship check and invitation delivery ordered with unfriend requests.
    private readonly SemaphoreSlim _inviteGate = new(1, 1);
    private readonly AttemptLimiter _attempts = new();

    public async Task HandleAsync(ClientSession session, Packet packet, CancellationToken ct)
    {
        if (packet.V != 1 || packet.Kind != "request" || string.IsNullOrWhiteSpace(packet.Type)
            || packet.Type.Length > 40 || string.IsNullOrWhiteSpace(packet.RequestId) || packet.RequestId.Length > 64)
        {
            session.CloseAfterSending(Packet.Event("ProtocolError", new
            {
                code = "BAD_PACKET", message = "Yêu cầu cần v=1, kind=request, type và requestId tối đa 64 ký tự."
            }), "BadPacket");
            return;
        }
        if (packet.Type == "Pong") return;
        try
        {
            object result;
            switch (packet.Type)
            {
                case "Hello":
                    result = new { protocolVersion = 1, rulesMode = games.RulesMode, mailMode = codes.MailMode };
                    break;
                case "Ping": result = new { }; break;
                case "Resume":
                    await _accountGate.WaitAsync(ct);
                    try { games.Resume(session, packet, packet.Read<ResumeRequest>()); }
                    finally { _accountGate.Release(); }
                    return;
                case "RequestRegistrationCode":
                    Limit("registration-code:" + session.RemoteAddress, 10, TimeSpan.FromMinutes(10));
                    result = await codes.RequestRegistrationAsync(packet.Read<RegistrationCodeRequest>().Email, ct);
                    break;
                case "Register":
                    Limit("register:" + session.RemoteAddress, 10, TimeSpan.FromMinutes(10));
                    await _accountGate.WaitAsync(ct);
                    try { result = await accounts.RegisterAsync(packet.Read<RegisterRequest>(), ct); }
                    finally { _accountGate.Release(); }
                    break;
                case "Login":
                    Limit("login:" + session.RemoteAddress, 20, TimeSpan.FromMinutes(1));
                    await _accountGate.WaitAsync(ct);
                    try
                    {
                        var account = await accounts.AuthenticateAsync(packet.Read<LoginRequest>(), ct);
                        // Re-read the stamp so an externally updated password cannot start a stale session.
                        var current = await store.FindByUsernameAsync(account.Username, ct);
                        if (current?.SecurityStamp != account.SecurityStamp)
                            throw new ServiceException("INVALID_CREDENTIALS", "Tên đăng nhập hoặc mật khẩu không đúng.");
                        games.Login(session, account.PublicInfo());
                        result = account.PublicInfo();
                    }
                    finally { _accountGate.Release(); }
                    break;
                case "Logout":
                    games.Logout(session);
                    session.CloseAfterSending(Packet.Reply(packet), "Logout");
                    return;
                case "RequestPasswordReset":
                    Limit("reset-request:" + session.RemoteAddress, 10, TimeSpan.FromMinutes(10));
                    result = await codes.RequestResetAsync(packet.Read<ResetCodeRequest>().Email, ct);
                    session.Send(Packet.Reply(packet, result, message:
                        "Nếu địa chỉ này đã đăng ký, bạn sẽ nhận được mã trong hộp thư. Hãy kiểm tra cả thư rác và chờ một phút trước khi yêu cầu mã mới."));
                    return;
                case "ResetPassword":
                    Limit("reset-submit:" + session.RemoteAddress, 20, TimeSpan.FromMinutes(10));
                    await _accountGate.WaitAsync(ct);
                    try
                    {
                        string userId = await codes.CompleteResetAsync(packet.Read<ResetPasswordRequest>(), ct);
                        session.Send(Packet.Reply(packet, message: "Đã đổi mật khẩu. Đăng nhập lại bằng mật khẩu mới."));
                        games.Revoke(userId);
                    }
                    finally { _accountGate.Release(); }
                    return;
                case "FindMatch": result = await games.FindMatchAsync(session, packet.Read<FindMatchRequest>(), ct); break;
                case "StartPractice": result = games.StartPractice(session, packet.Read<PracticeRequest>()); break;
                case "Hint": result = await games.HintAsync(session, packet.Read<PracticeAction>(), ct); break;
                case "Undo": result = games.Undo(session, packet.Read<PracticeAction>()); break;
                case "CreateRoom": result = games.CreateRoom(session, packet.Read<CreateRoomRequest>()); break;
                case "InviteFriend":
                {
                    var user = RequireUser(session);
                    var invite = packet.Read<InviteFriendRequest>();
                    if (invite.Username is not { Length: >= 3 and <= 20 })
                        throw new ServiceException("BAD_INPUT", "Tên người chơi không hợp lệ.");
                    Limit("invite:" + user.Id, 10, TimeSpan.FromMinutes(1));
                    await _inviteGate.WaitAsync(ct);
                    try
                    {
                        var profile = await store.PeopleAsync(user.Id, new("profile", invite.Username), ct);
                        if (profile.Players.SingleOrDefault() is not { Relation: "friend" } friend)
                            throw new ServiceException("NOT_FRIEND", "Chỉ có thể mời người đã kết bạn.");
                        result = games.CreateRoom(session, new(invite.Color), friend.Username);
                    }
                    finally { _inviteGate.Release(); }
                    break;
                }
                case "DeclineInvite": result = games.DeclineInvite(session, packet.Read<RoomCode>()); break;
                case "JoinRoom": result = games.JoinRoom(session, packet.Read<RoomCode>()); break;
                case "CancelMatch": result = games.CancelMatch(session); break;
                case "Ready": result = games.Ready(session, packet.Read<MatchRequest>()); break;
                case "GetState": result = games.GetState(session, packet.Read<MatchRequest>()); break;
                case "Move": result = games.Move(session, packet.Read<MoveRequest>()); break;
                case "OfferDraw": case "AcceptDraw": case "DeclineDraw":
                    result = games.Draw(session, packet.Read<MatchRequest>(), packet.Type); break;
                case "Rematch": result = await games.RematchAsync(session, packet.Read<MatchRequest>(), ct); break;
                case "LiveGames": result = games.LiveGames(session); break;
                case "Watch": games.Watch(session, packet, packet.Read<MatchRequest>()); return;
                case "StopWatching": RequireUser(session); games.StopWatching(session); result = new { }; break;
                case "People":
                {
                    var user = RequireUser(session);
                    var request = packet.Read<PeopleRequest>();
                    if (request.Tab is not ("friends" or "search" or "requests")
                        || request.Search is not { Length: <= 20 } || request.Offset < 0)
                        throw new ServiceException("BAD_INPUT", "Yêu cầu danh sách người chơi không hợp lệ.");
                    var people = await store.PeopleAsync(user.Id, request, ct);
                    result = people with { Players = people.Players.Select(p => p with { Status = games.StatusOf(p.Username) }).ToArray() };
                    break;
                }
                case "Friend":
                {
                    var user = RequireUser(session);
                    var action = packet.Read<FriendAction>();
                    if (action.Username is not { Length: >= 3 and <= 20 } ||
                        action.Action is not ("send" or "accept" or "decline" or "cancel" or "remove"))
                        throw new ServiceException("BAD_INPUT", "Thao tác bạn bè không hợp lệ.");
                    var other = await store.FindByUsernameAsync(action.Username, ct);
                    if (other == null || other.Id == user.Id) throw new ServiceException("NO_PLAYER", "Người chơi không hợp lệ.");
                    if (action.Action == "remove")
                    {
                        await _inviteGate.WaitAsync(ct);
                        try
                        {
                            await store.ChangeFriendAsync(user.Id, other.Id, action.Action, ct);
                            games.FriendshipRemoved(user.Id, other.Id);
                        }
                        finally { _inviteGate.Release(); }
                    }
                    else await store.ChangeFriendAsync(user.Id, other.Id, action.Action, ct);
                    games.FriendChanged(other.Id);
                    result = new { };
                    break;
                }
                case "Profile":
                {
                    var user = RequireUser(session);
                    string username = packet.Read<string>()?.Trim() ?? "";
                    if (username is not { Length: >= 3 and <= 20 })
                        throw new ServiceException("BAD_INPUT", "Tên người chơi không hợp lệ.");
                    var account = await store.FindByUsernameAsync(username, ct) ?? throw new ServiceException("NO_PLAYER", "Không tìm thấy người chơi.");
                    var person = (await store.PeopleAsync(user.Id, new("profile", account.Username), ct)).Players.Single();
                    result = await games.Archive.ProfileAsync(person with { Status = games.StatusOf(person.Username) }, account.PublicInfo(), ct);
                    break;
                }
                case "AvatarPhoto":
                {
                    RequireUser(session);
                    string key = packet.Read<string>();
                    if (!Avatars.IsPhoto(key)) throw new ServiceException("BAD_INPUT", "Ảnh đại diện không hợp lệ.");
                    byte[]? photo = await store.PhotoAsync(key, ct);
                    if (photo is null) throw new ServiceException("NO_AVATAR", "Không tìm thấy ảnh đại diện.");
                    result = new AvatarUpload(photo);
                    break;
                }
                case "Lobby": case "Avatar":
                    var player = RequireUser(session);
                    if (packet.Type == "Avatar")
                    {
                        string key;
                        byte[]? bytes = null;
                        if (packet.Data.ValueKind == JsonValueKind.String)
                        {
                            key = packet.Read<string>();
                            if (!Avatars.Pieces.Contains(key)) throw new ServiceException("BAD_INPUT", "Ảnh đại diện không hợp lệ.");
                        }
                        else
                        {
                            Limit("avatar:" + player.Id, 15, TimeSpan.FromMinutes(1));
                            bytes = NormalizePhoto(packet.Read<AvatarUpload>().Photo);
                            key = Guid.NewGuid().ToString("N");
                        }
                        await store.SetAvatarAsync(player.Id, key, bytes, ct);
                        player = games.AvatarChanged(session, key);
                    }
                    var info = await games.Archive.LobbyAsync(player, games.OnlineCount, ct);
                    result = info with { Engine = _reviews.Available, Coach = ai?.CoachEnabled == true, Moderation = ai?.ModerationEnabled == true,
                        RulesAvailable = games.RulesAvailable };
                    break;
                case "Replay": case "Review":
                    var owner = RequireUser(session);
                    var page = packet.Read<ReplayRequest>();
                    if (page.Offset < 0) throw new ServiceException("BAD_INPUT", "Trang không hợp lệ.");
                    var moves = await games.Archive.MovesAsync(page.MatchId, owner.Id, ct);
                    result = packet.Type == "Review" ? _reviews.Page(page.MatchId, moves, page.Offset)
                        : new ReplayPage(ReplayPage.InitialBoard, moves.Length, moves.Skip(page.Offset).Take(40).ToArray());
                    break;
                case "LobbyChat": case "Chat":
                    Limit("chat:" + session.Id, 30, TimeSpan.FromMinutes(1));
                    var chat = packet.Read<ChatRequest>();
                    bool lobby = packet.Type == "LobbyChat";
                    games.ValidateChat(session, chat, lobby);
                    var sender = RequireUser(session);
                    await _filter.CheckAsync(sender.Id, chat.Text, ct, sender.Username);
                    result = games.Chat(session, chat, lobby);
                    break;
                case "Resign": result = games.Resign(session, packet.Read<MatchRequest>()); break;
                default: throw new ServiceException("UNKNOWN_COMMAND", "Lệnh chưa được hỗ trợ.");
            }
            session.Send(Packet.Reply(packet, result));
            log.Write(packet.Type, session.Id, code: "OK");
        }
        catch (ServiceException ex)
        {
            session.Send(Packet.Reply(packet, code: ex.Code, message: ex.Message, ok: false));
            log.Write("RequestRejected", session.Id, code: ex.Code);
        }
        catch (JsonException)
        {
            session.Send(Packet.Reply(packet, code: "BAD_INPUT", message: "Dữ liệu yêu cầu không đúng cấu trúc.", ok: false));
        }
        catch (OperationCanceledException) when (ct.IsCancellationRequested) { }
        catch (Exception ex)
        {
            log.Write("RequestFailed", session.Id, code: ex.GetType().Name);
            session.Send(Packet.Reply(packet, code: "SERVER_ERROR", message: "Không xử lý được yêu cầu. Vui lòng thử lại sau.", ok: false));
        }
    }

    private static UserInfo RequireUser(ClientSession session) => session.User ??
        throw new ServiceException("AUTH_REQUIRED", "Vui lòng đăng nhập.");

    private static byte[] NormalizePhoto(byte[] bytes)
    {
        static ServiceException Invalid() => new("BAD_IMAGE", "Ảnh đại diện phải là JPEG vuông 128 × 128, tối đa 10 KiB.");
        if (bytes is not { Length: >= 16 and <= Avatars.MaxBytes }) throw Invalid();
        using var codec = SKCodec.Create(new MemoryStream(bytes));
        if (codec == null || codec.EncodedFormat != SKEncodedImageFormat.Jpeg ||
            codec.Info.Width != Avatars.Size || codec.Info.Height != Avatars.Size) throw Invalid();
        using var image = new SKBitmap(Avatars.Size, Avatars.Size);
        if (codec.GetPixels(image.Info, image.GetPixels()) != SKCodecResult.Success) throw Invalid();
        for (int quality = 90; quality >= 45; quality -= 15)
        {
            using var photo = image.Encode(SKEncodedImageFormat.Jpeg, quality);
            if (photo.Size <= Avatars.MaxBytes) return photo.ToArray();
        }
        throw Invalid();
    }

    private void Limit(string key, int count, TimeSpan interval)
    {
        if (!_attempts.Take(key, count, interval))
            throw new ServiceException("RATE_LIMITED", "Thao tác quá nhanh. Vui lòng thử lại sau.");
    }
}
