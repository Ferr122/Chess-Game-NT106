using System.Text.Json;
using ChessSever.Accounts;
using ChessSever.Game;
using ChessSever.Networking;
using ChessSever.Services;
using Shared;
using Shared.Protocol;

namespace ChessSever.Routing;

public sealed class PacketRouter(IAccountStore store, AccountService accounts, PasswordResetService resets,
    GameCoordinator games, ServerLog log)
{
    // Bounded authentication concurrency protects game/heartbeat handling from password-hash bursts.
    // Serializing login/reset also makes session revocation atomic with respect to new logins.
    private readonly SemaphoreSlim _accountGate = new(1, 1);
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
                    result = new { protocolVersion = 1, rulesMode = games.RulesMode, mailMode = resets.MailMode };
                    break;
                case "Ping": result = new { }; break;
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
                    result = await resets.RequestAsync(packet.Read<ResetCodeRequest>().Email, ct);
                    session.Send(Packet.Reply(packet, result, message:
                        "Nếu email đã đăng ký, mã sẽ được gửi đến hộp thư. Kiểm tra cả thư rác; chờ một phút trước khi gửi lại."));
                    return;
                case "ResetPassword":
                    Limit("reset-submit:" + session.RemoteAddress, 20, TimeSpan.FromMinutes(10));
                    await _accountGate.WaitAsync(ct);
                    try
                    {
                        string userId = await resets.CompleteAsync(packet.Read<ResetPasswordRequest>(), ct);
                        session.Send(Packet.Reply(packet, message: "Đã đổi mật khẩu. Đăng nhập lại bằng mật khẩu mới."));
                        games.Revoke(userId);
                    }
                    finally { _accountGate.Release(); }
                    return;
                case "FindMatch": result = games.FindMatch(session); break;
                case "CancelMatch": result = games.CancelMatch(session); break;
                case "Ready": result = games.Ready(session, packet.Read<MatchRequest>()); break;
                case "GetState": result = games.GetState(session, packet.Read<MatchRequest>()); break;
                case "Move": result = games.Move(session, packet.Read<MoveRequest>()); break;
                case "Chat":
                    Limit("chat:" + session.Id, 30, TimeSpan.FromMinutes(1));
                    result = games.Chat(session, packet.Read<ChatRequest>());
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

    private void Limit(string key, int count, TimeSpan interval)
    {
        if (!_attempts.Take(key, count, interval))
            throw new ServiceException("RATE_LIMITED", "Thao tác quá nhanh. Vui lòng thử lại sau.");
    }
}
