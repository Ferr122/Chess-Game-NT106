using ChessSever.Services;
using Shared;

namespace Chess.Tests;

internal static class LiveTests
{
    public static async Task WatchAsync()
    {
        await using var fixture = new ServerFixture();
        int port = await fixture.Port;
        await using var a = await TestPeer.ConnectAsync(port);
        await using var b = await TestPeer.ConnectAsync(port);
        await using var viewer = await TestPeer.ConnectAsync(port);
        await using var second = await TestPeer.ConnectAsync(port);
        Check.Error(await viewer.SendAsync("LiveGames", new { }), "AUTH_REQUIRED");
        await a.RegisterAndLoginAsync("whiteplayer", fixture.Mail);
        await b.RegisterAndLoginAsync("blackplayer", fixture.Mail);
        await viewer.RegisterAndLoginAsync("visitor", fixture.Mail);
        await second.RegisterAndLoginAsync("observer", fixture.Mail);
        async Task<LiveGame[]> ListAsync() => (await viewer.SendAsync("LiveGames", new { })).Read<LiveGame[]>();
        Check.Ok(await a.SendAsync("FindMatch", new { }));
        Check.Ok(await b.SendAsync("FindMatch", new { }));
        var match = new MatchRequest((await a.EventAsync("MatchFound")).Read<MatchState>().MatchId);
        Check.That((await ListAsync()).Length == 0, "Unstarted game listed");
        Check.Error(await viewer.SendAsync("Watch", match), "NOT_LIVE");
        Check.Ok(await a.SendAsync("Ready", match));
        var start = (await b.SendAsync("Ready", match)).Read<MatchState>();
        Check.That((await ListAsync()).Single() is { White: "whiteplayer", Black: "blackplayer", Viewers: 0, TurnStartedMs: > 0 }, "Listing missing");
        Check.Error(await a.SendAsync("Watch", match), "IN_MATCH");
        Check.Ok(await viewer.SendAsync("FindMatch", new { }));
        Check.Error(await viewer.SendAsync("Watch", match), "ALREADY_WAITING");
        Check.Ok(await viewer.SendAsync("CancelMatch", new { }));
        var opening = (await viewer.SendAsync("Watch", match)).Read<LivePosition>();
        Check.That(opening.Board == start.Board && opening.Game.Viewers == 1, "Missing initial position");
        Check.Ok(await second.SendAsync("Watch", match));
        Check.That(await fixture.Monitor.SnapshotAsync(default) is { Active: 1, Online: 4, Watching: 2 }, "Wrong dashboard counts");
        Check.Error(await viewer.SendAsync("FindMatch", new { }), "WATCHING");
        var move = new MoveRequest(match.MatchId, start.Version, "e2", "e4");
        Check.Error(await viewer.SendAsync("Move", move), "NOT_IN_MATCH");
        Check.Error(await viewer.SendAsync("Resign", match), "NOT_IN_MATCH");
        Check.Error(await viewer.SendAsync("Chat", new ChatRequest(match.MatchId, "Xin chào")), "NOT_IN_MATCH");
        Check.Ok(await a.SendAsync("Chat", new ChatRequest(match.MatchId, "Tin riêng")));
        var after = (await a.SendAsync("Move", move)).Read<MatchState>();
        var update = (await viewer.EventAsync("LivePosition")).Read<LivePosition>();
        Check.That(update.Board == after.Board && update.Notation.SequenceEqual(["e4"]) && update.Game.SideToMove == "black"
            && !viewer.Events.Any(e => e.Type is "ChatReceived" or "ResumeTicket" or "MoveApplied"), "Spectator payload");
        Check.Ok(await viewer.SendAsync("StopWatching", new { }));
        await second.Connection.DisposeAsync();
        await Check.EventuallyAsync(() => fixture.Games.OnlineCount == 3, "Disconnected observer stayed online");
        Check.That((await ListAsync()).Single().Viewers == 0, "Spectator not released");
        var late = (await viewer.SendAsync("Watch", match)).Read<LivePosition>();
        Check.That(late.Board == after.Board && late.LastMove == "e2e4", "Late join is stale");
        Check.Ok(await b.SendAsync("Resign", match));
        var end = (await viewer.EventAsync("LivePosition", e => e.Read<LivePosition>().Result != null)).Read<LivePosition>();
        Check.That(end is { Result: "1-0", Reason: "Resigned", Game.TurnStartedMs: 0 }, "Final result or clock incorrect");
        Check.That((await ListAsync()).Length == 0, "Ended game still listed");
        Check.Ok(await viewer.SendAsync("FindMatch", new { }));
        Check.Ok(await viewer.SendAsync("CancelMatch", new { }));
        var code = (await a.SendAsync("CreateRoom", new CreateRoomRequest())).Read<RoomCode>();
        Check.Ok(await b.SendAsync("JoinRoom", code));
        var hidden = new MatchRequest((await a.EventAsync("MatchFound", p => p.Read<MatchState>().Mode == "private")).Read<MatchState>().MatchId);
        Check.Ok(await a.SendAsync("Ready", hidden));
        Check.Ok(await b.SendAsync("Ready", hidden));
        Check.That((await ListAsync()).Length == 0, "Private game listed");
        Check.Error(await viewer.SendAsync("Watch", hidden), "NOT_LIVE");
    }

    public static async Task MonitorAsync()
    {
        await using var fixture = new ServerFixture();
        await using var player = await TestPeer.ConnectAsync(await fixture.Port);
        var user = await player.RegisterAndLoginAsync("friendly", fixture.Mail);
        var monitor = fixture.Monitor;
        Check.That(await monitor.ModerateAsync(user.Id, ModerationAction.Warn, default), "Warning failed");
        await player.EventAsync("ModeratorNotice");
        Check.Error(await player.SendAsync("LobbyChat", new ChatRequest("", "đ.c.m")), "CHAT_BLOCKED");
        Check.That(await monitor.ModerateAsync(user.Id, ModerationAction.Mute, default), "Mute failed");
        var chat = new ChatRequest("", "Xin chào bạn");
        Check.Error(await player.SendAsync("LobbyChat", chat), "CHAT_MUTED");
        var snapshot = await monitor.SnapshotAsync(default);
        Check.That(snapshot.Players.Single().Restriction is { Count: 1, Until: not null } && snapshot.Activity.Any(e => e.Action == "Mute")
            && snapshot.Activity.All(e => !e.ToString().Contains(chat.Text)), "Moderation status or log incorrect");
        Check.That(await monitor.ModerateAsync(user.Id, ModerationAction.Unmute, default), "Unmute failed");
        Check.Ok(await player.SendAsync("LobbyChat", chat));
        Check.Ok(await player.SendAsync("CreateRoom", new CreateRoomRequest()));
        Check.That((await monitor.SnapshotAsync(default)).Waiting == 1, "Waiting count");
    }
}
