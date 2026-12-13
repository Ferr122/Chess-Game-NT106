using ChessSever.Game;
using ChessSever.Networking;
using ChessSever.Routing;
using ChessSever.Services;
using Shared;

namespace ChessSever;

public sealed record PlayerStatus(UserInfo User, string Status, ChatRestriction? Restriction);
public sealed record ServerSnapshot(int Connections, int Online, int Active, int Watching, int Waiting,
    PlayerStatus[] Players, Activity[] Activity);

// This object is handed directly to the local host. No administration commands are routed over game TCP.
public sealed class ServerMonitor(TcpGameServer server, GameCoordinator games, PacketRouter router, ServerLog log)
{
    public async Task<ServerSnapshot> SnapshotAsync(CancellationToken ct)
    {
        var restricted = await router.Filter.RestrictionsAsync(ct);
        var online = games.Players();
        List<PlayerStatus> players = [];
        foreach (var p in online)
        {
            restricted.Remove(p.User.Id, out var restriction);
            players.Add(p with { Restriction = restriction });
        }
        foreach (var (id, restriction) in restricted)
            players.Add(new(new(id, restriction.Username), "Ngoại tuyến", restriction));
        return new(server.ConnectionCount, online.Length, games.ActiveCount, online.Count(p => p.Status == "Đang xem"),
            online.Count(p => p.Status is "Đang tìm đối thủ" or "Chờ trong phòng"),
            players.OrderBy(p => p.User.Username).ToArray(), log.Recent());
    }

    public async Task<bool> ModerateAsync(string id, ModerationAction action, CancellationToken ct)
    {
        var message = action switch
        {
            ModerationAction.Warn => "Quản trị viên nhắc bạn giữ lịch sự khi trò chuyện.",
            ModerationAction.Mute => "Quản trị viên đã tạm khóa quyền nhắn tin của bạn trong 15 phút.",
            ModerationAction.Unmute => "Bạn có thể nhắn tin trở lại.",
            _ => throw new ArgumentOutOfRangeException(nameof(action))
        };
        var player = (await SnapshotAsync(ct)).Players.FirstOrDefault(p => p.User.Id == id);
        if (player == null || (action == ModerationAction.Warn && player.Status == "Ngoại tuyến")) return false;
        await router.Filter.ModerateAsync(player.User, action, ct);
        bool sent = games.NotifyPlayer(id, message);
        log.Write(action.ToString(), code: player.User.Username);
        return sent || action != ModerationAction.Warn;
    }
}
