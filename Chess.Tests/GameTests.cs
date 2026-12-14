using System.Net.Sockets;
using System.Security.Authentication;
using ChessSever;
using Shared;
using Shared.Protocol;

namespace Chess.Tests;

internal static class GameTests
{
    public static async Task RoomsAndStateAsync()
    {
        await using var fixture = new ServerFixture();
        int port = await fixture.Port;
        await using var a = await TestPeer.ConnectAsync(port);
        await using var b = await TestPeer.ConnectAsync(port);
        await using var c = await TestPeer.ConnectAsync(port);
        await using var d = await TestPeer.ConnectAsync(port);
        Check.Error(await a.SendAsync("FindMatch", new { }), "AUTH_REQUIRED");
        var alice = await a.RegisterAndLoginAsync("alice", fixture.Mail);
        await b.RegisterAndLoginAsync("bob", fixture.Mail);
        await c.RegisterAndLoginAsync("carol", fixture.Mail);
        await d.RegisterAndLoginAsync("dave", fixture.Mail);
        await using (var duplicate = await TestPeer.ConnectAsync(port))
            Check.Error(await duplicate.SendAsync("Login", new LoginRequest("alice", "Password123")), "ALREADY_ONLINE");

        Check.Ok(await a.SendAsync("FindMatch", new { }));
        Check.Ok(await a.SendAsync("FindMatch", new { }));
        Check.Ok(await b.SendAsync("FindMatch", new { }));
        var initial = (await a.EventAsync("MatchFound")).Read<MatchState>();
        Check.That(initial.White.UserId == alice.Id && initial.Status == "awaitingReady", "Pairing/colors failed");
        await c.SendAsync("FindMatch", new { });
        await d.SendAsync("FindMatch", new { });
        var other = (await c.EventAsync("MatchFound")).Read<MatchState>();
        Check.That(initial.MatchId != other.MatchId && fixture.Games.RoomCount == 2, "Rooms collided");
        Check.Error(await c.SendAsync("GetState", new MatchRequest(initial.MatchId)), "NOT_IN_MATCH");
        Check.Error(await a.SendAsync("Move", new MoveRequest(initial.MatchId, 0, "e2", "e4")), "MATCH_NOT_ACTIVE");
        Check.Ok(await a.SendAsync("Ready", new MatchRequest(initial.MatchId)));
        Check.Ok(await a.SendAsync("Ready", new MatchRequest(initial.MatchId)));
        var afterFirst = (await a.SendAsync("GetState", new MatchRequest(initial.MatchId))).Read<MatchState>();
        Check.That(afterFirst.Version == 1 && !afterFirst.Black.Ready, "Ready must be idempotent");
        Check.Ok(await b.SendAsync("Ready", new MatchRequest(initial.MatchId)));
        var started = (await a.EventAsync("MatchStarted")).Read<MatchState>();
        Check.That(started.Version == 2 && started.Status == "active", "Match started before both ready");
        Check.Error(await b.SendAsync("Move", new MoveRequest(initial.MatchId, 2, "e7", "e5")), "NOT_YOUR_TURN");
        Check.Error(await a.SendAsync("Move", new MoveRequest(initial.MatchId, 2, "a9", "a4")), "BAD_INPUT");
        Check.Error(await a.SendAsync("Move", new MoveRequest(initial.MatchId, 2, "e2", "e5")), "INVALID_MOVE");
        Check.Ok(await a.SendAsync("Move", new MoveRequest(initial.MatchId, 2, "e2", "e4")));
        Check.Error(await a.SendAsync("Move", new MoveRequest(initial.MatchId, 2, "e2", "e4")), "OUT_OF_SYNC");
        MatchState movedA = (await a.EventAsync("MoveApplied")).Read<MatchState>();
        MatchState movedB = (await b.EventAsync("MoveApplied")).Read<MatchState>();
        Check.That(movedA == movedB && movedA.Ply == 1 && movedA.Board[28] == 'P' && movedA.Board[12] == '.',
            "Clients diverged after move");
        Check.Ok(await b.SendAsync("Move", new MoveRequest(initial.MatchId, 3, "e7", "e5")));
        var refreshed = await a.SendAsync("GetState", new MatchRequest(initial.MatchId));
        Check.Ok(refreshed);
        Check.That(refreshed.Read<MatchState>().Version == 4, "GetState did not return latest board");

        for (int i = 0; i < 20; i++)
            Check.Ok(await a.SendAsync("Chat", new ChatRequest(initial.MatchId, "Tiếng Việt ♟ " + i)));
        await b.EventAsync("ChatReceived", e => e.Data.GetProperty("text").GetString() == "Tiếng Việt ♟ 19");
        Check.That(b.Events.Count(e => e.Type == "ChatReceived") == 20, "Chat burst lost messages");
        Check.That(!c.Events.Any(e => e.Type is "MoveApplied" or "ChatReceived"), "Cross-room data leak");
        Check.Ok(await b.SendAsync("Resign", new MatchRequest(initial.MatchId)));
        var ended = (await a.EventAsync("MatchEnded")).Read<MatchState>();
        Check.That(ended.WinnerId == alice.Id && ended.Status == "finished", "Resign result failed");
        Check.Ok(await a.SendAsync("GetState", new MatchRequest(initial.MatchId)));
        Check.Ok(await a.SendAsync("FindMatch", new { }));
        Check.Ok(await a.SendAsync("CancelMatch", new { }));
        Check.Ok(await a.SendAsync("CancelMatch", new { }));
    }

    public static async Task TenClientsAndCleanupAsync()
    {
        await using var fixture = new ServerFixture(reconnectGrace: TimeSpan.FromMilliseconds(300));
        int port = await fixture.Port;
        var peers = new List<TestPeer>();
        try
        {
            for (int i = 0; i < 10; i++) peers.Add(await TestPeer.ConnectAsync(port));
            var users = await Task.WhenAll(peers.Select((peer, i) => peer.RegisterAndLoginAsync("player" + i, fixture.Mail)));
            await Task.WhenAll(peers.Select(p => p.SendAsync("Ping", new { })));
            await Task.WhenAll(peers.Select(p => p.SendAsync("FindMatch", new { })));
            await Check.EventuallyAsync(() => fixture.Games.RoomCount == 5, "Ten clients did not form five rooms");
            var states = await Task.WhenAll(peers.Select(async p => (await p.EventAsync("MatchFound")).Read<MatchState>()));
            Check.That(states.Select(s => s.MatchId).Distinct().Count() == 5, "Duplicate room memberships");
            await Task.WhenAll(peers.Select((p, i) => p.SendAsync("Ready", new MatchRequest(states[i].MatchId))));
            var groups = peers.Select((p, i) => (Peer: p, State: states[i], User: users[i])).GroupBy(x => x.State.MatchId).ToArray();
            await groups[0].First().Peer.DisposeAsync();
            var partner = groups[0].Last().Peer;
            var ended = (await partner.EventAsync("MatchEnded")).Read<MatchState>();
            Check.That(ended.Status == "finished" && ended.EndReason == "OpponentDisconnected"
                && ended.WinnerId == groups[0].Last().User.Id,
                "Disconnect did not forfeit active room");
            Check.Ok(await groups[1].First().Peer.SendAsync("Ping", new { }));
            await Check.EventuallyAsync(() => fixture.Games.RoomCount == 4, "Ended room leaked");
        }
        finally { foreach (var peer in peers) await peer.DisposeAsync(); }
        await Check.EventuallyAsync(() => fixture.Server.ConnectionCount == 0 && fixture.Games.RoomCount == 0
            && fixture.Games.OnlineCount == 0, "Sessions or rooms leaked after disconnect");
    }

    public static async Task TimeoutsAndShutdownAsync()
    {
        await using var fixture = new ServerFixture(new ServerOptions
        {
            Port = 0, HeartbeatInterval = TimeSpan.FromMilliseconds(100),
            IdleTimeout = TimeSpan.FromMilliseconds(800), ReadyTimeout = TimeSpan.FromMilliseconds(400)
        });
        int port = await fixture.Port;
        await using var a = await TestPeer.ConnectAsync(port);
        await using var b = await TestPeer.ConnectAsync(port);
        await a.RegisterAndLoginAsync("ready_a", fixture.Mail);
        await b.RegisterAndLoginAsync("ready_b", fixture.Mail);
        await a.SendAsync("FindMatch", new { });
        await b.SendAsync("FindMatch", new { });
        Check.That((await a.EventAsync("MatchEnded")).Read<MatchState>().EndReason == "ReadyTimeout", "Missing ready timeout");
        // Idle player still answers heartbeat, so taking time to think must not disconnect it.
        await Task.Delay(1000);
        Check.Ok(await a.SendAsync("Ping", new { }));
        using (var silent = new TcpClient())
        {
            await silent.ConnectAsync("127.0.0.1", port);
            await Check.EventuallyAsync(() => fixture.Server.ConnectionCount == 3, "Silent client not accepted");
            await Check.EventuallyAsync(() => fixture.Server.ConnectionCount == 2, "Missing heartbeat timeout");
        }
        await fixture.StopAsync();
        await a.EventAsync("ServerShutdown");
        await Check.EventuallyAsync(() => a.DisconnectReason is not null, "Client did not see shutdown");
    }

    public static async Task TlsAsync()
    {
        using var certificate = TestCertificate.Create();
        await using var fixture = new ServerFixture(new ServerOptions { Port = 0, Certificate = certificate });
        int port = await fixture.Port;
        await using var correct = await TestPeer.ConnectAsync(port, tls: true, pin: TestCertificate.Pin(certificate), host: "localhost");
        Check.Ok(await correct.SendAsync("Ping", new { }));
        await Check.ThrowsAsync<AuthenticationException>(async () =>
        {
            await using var wrong = await TestPeer.ConnectAsync(port, tls: true, pin: new string('0', 64), host: "localhost");
        });
        await Check.ThrowsAsync<AuthenticationException>(async () =>
        {
            await using var untrusted = await TestPeer.ConnectAsync(port, tls: true, host: "localhost");
        });
        Check.Ok(await correct.SendAsync("Ping", new { }));
    }
}
