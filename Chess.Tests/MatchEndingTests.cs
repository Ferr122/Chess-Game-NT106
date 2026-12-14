using System.Net.Sockets;
using ChessSever;
using ChessSever.Game;
using Shared;
using Shared.Protocol;

namespace Chess.Tests;

internal static class MatchEndingTests
{
    public static async Task CheckmateOverTcpAsync()
    {
        foreach (bool blackWins in new[] { true, false })
        {
            await using var fixture = new ServerFixture();
            int port = await fixture.Port;
            await using var white = await TestPeer.ConnectAsync(port);
            await using var black = await TestPeer.ConnectAsync(port);
            var whiteUser = await white.RegisterAndLoginAsync("mate_white", fixture.Mail);
            var blackUser = await black.RegisterAndLoginAsync("mate_black", fixture.Mail);
            MatchState state = await StartAsync(white, black);
            string[] moves = blackWins ? ["f2f3", "e7e5", "g2g4", "d8h4"]
                : ["e2e4", "e7e5", "d1h5", "b8c6", "f1c4", "g8f6", "h5f7"];
            for (int i = 0; i < moves.Length; i++)
            {
                string move = moves[i];
                var response = await (i % 2 == 0 ? white : black).SendAsync("Move",
                    new MoveRequest(state.MatchId, state.Version, move[..2], move[2..]));
                Check.Ok(response);
                state = response.Read<MatchState>();
            }
            var endedWhite = (await white.EventAsync("MatchEnded")).Read<MatchState>();
            var endedBlack = (await black.EventAsync("MatchEnded")).Read<MatchState>();
            string winnerId = blackWins ? blackUser.Id : whiteUser.Id;
            Check.That(state == endedWhite && state == endedBlack && state.Status == "finished"
                && state.EndReason == "Checkmate" && state.WinnerId == winnerId && state.InCheck,
                "Server did not publish the same checkmate result to both players and Move response");
            Check.That(state.Ply == moves.Length && state.Version == 3 + moves.Length,
                "Final move/end versions are inconsistent");
            Check.That(MatchResult.FromState(state, winnerId)?.Title == "Chiến thắng", "Winner did not get victory text");
            string loserId = blackWins ? whiteUser.Id : blackUser.Id;
            Check.That(MatchResult.FromState(state, loserId)?.Title == "Thua cuộc", "Loser did not get defeat text");
            Check.Error(await white.SendAsync("Move", new MoveRequest(state.MatchId, state.Version, "a2", "a3")), "NOT_IN_MATCH");

            var loser = blackWins ? white : black;
            var winner = blackWins ? black : white;
            await loser.DisposeAsync();
            await Check.EventuallyAsync(() => fixture.Server.ConnectionCount == 1 && fixture.Games.RoomCount == 0,
                "Finished match or loser session leaked");
            var saved = await winner.SendAsync("GetState", new MatchRequest(state.MatchId));
            Check.Ok(saved);
            Check.That(saved.Read<MatchState>() == state, "Disconnect overwrote the checkmate result");
            Check.That(winner.Events.Count(e => e.Type == "MatchEnded") == 1, "Checkmate announced twice");
            Check.Ok(await winner.SendAsync("FindMatch", new { }));
            Check.Ok(await winner.SendAsync("CancelMatch", new { }));
        }

        var rules = new InitialPositionRules(ChessRulesTests.Position("k7/8/1QK5/8/8/8/8/8", "white"));
        await using var drawFixture = new ServerFixture(rules: rules);
        await using var a = await TestPeer.ConnectAsync(await drawFixture.Port);
        await using var b = await TestPeer.ConnectAsync(await drawFixture.Port);
        await a.RegisterAndLoginAsync("draw_white", drawFixture.Mail);
        await b.RegisterAndLoginAsync("draw_black", drawFixture.Mail);
        var started = await StartAsync(a, b);
        var drawReply = await a.SendAsync("Move", new MoveRequest(started.MatchId, started.Version, "b6", "c7"));
        Check.Ok(drawReply);
        var drawA = (await a.EventAsync("MatchEnded")).Read<MatchState>();
        var drawB = (await b.EventAsync("MatchEnded")).Read<MatchState>();
        Check.That(drawA == drawB && drawA == drawReply.Read<MatchState>() && drawA.Status == "finished"
            && drawA.EndReason == "Stalemate" && drawA.WinnerId is null
            && MatchResult.FromState(drawA, drawA.White.UserId)?.Title == "Hòa cờ", "Stalemate result was not a draw");
    }

    public static async Task ResumeAsync()
    {
        await using var fixture = new ServerFixture();
        int port = await fixture.Port;
        await using var white = await TestPeer.ConnectAsync(port);
        await using var black = await TestPeer.ConnectAsync(port);
        await white.RegisterAndLoginAsync("rejoin_white", fixture.Mail);
        await black.RegisterAndLoginAsync("rejoin_black", fixture.Mail);
        var start = await StartAsync(white, black);
        var ticket = (await white.EventAsync("ResumeTicket")).Read<ResumeTicket>();
        Check.That(ticket.GraceSeconds == 30 && ticket.MatchId == start.MatchId, "Wrong grace or match");
        var first = new MoveRequest(start.MatchId, start.Version, "e2", "e4");
        Check.Ok(await white.SendAsync("Move", first));
        await white.DisposeAsync();
        var offline = (await black.EventAsync("OpponentConnection")).Read<OpponentConnection>();
        Check.That(offline.SecondsLeft > 0 && fixture.Games.OnlineCount == 1 && fixture.Games.RoomCount == 1,
            "Seat lost or disconnected player counted as online");
        var reply = await black.SendAsync("Move", new MoveRequest(start.MatchId, start.Version + 1, "e7", "e5"));
        Check.Ok(reply);
        var state = reply.Read<MatchState>();
        await using var joined = await TestPeer.ConnectAsync(port);
        var resume = new ResumeRequest(start.MatchId, ticket.Key, 0);
        var restored = await joined.SendAsync("Resume", resume);
        Check.Ok(restored);
        var missing = (await joined.EventAsync("ResumeMoves")).Read<PlayedMove[]>();
        Check.That(missing.Select(m => m.San).SequenceEqual(["e4", "e5"]) && restored.Read<ResumeResult>().State == state,
            "Move gap, changed clock or mismatched state on resume");
        await black.EventAsync("OpponentConnection", e => e.Read<OpponentConnection>().SecondsLeft == 0);
        Check.Error(await joined.SendAsync("Move", first), "OUT_OF_SYNC");
        Check.Ok(await joined.SendAsync("Move", new MoveRequest(start.MatchId, state.Version, "g1", "f3")));
        await black.EventAsync("MoveApplied", e => e.Read<MatchState>().Ply == 3);
        Check.Ok(await joined.SendAsync("Logout", new { }));
        var ended = (await black.EventAsync("MatchEnded")).Read<MatchState>();
        Check.That(ended.WinnerId == start.Black.UserId && ended.EndReason == "OpponentLeft", "Logout after reconnect");
        Check.That(fixture.Games.RoomCount == 0, "Resumed game leaked");
    }

    public static async Task DeparturesAsync()
    {
        foreach (bool logout in new[] { true, false })
        foreach (bool whiteLeaves in new[] { true, false })
        {
            await using var fixture = new ServerFixture(reconnectGrace: TimeSpan.FromMilliseconds(300));
            int port = await fixture.Port;
            await using var white = await TestPeer.ConnectAsync(port);
            await using var black = await TestPeer.ConnectAsync(port);
            var whiteUser = await white.RegisterAndLoginAsync("leave_white", fixture.Mail);
            var blackUser = await black.RegisterAndLoginAsync("leave_black", fixture.Mail);
            MatchState started = await StartAsync(white, black);
            TestPeer leaving = whiteLeaves ? white : black, remaining = whiteLeaves ? black : white;
            if (logout) Check.Ok(await leaving.SendAsync("Logout", new { }));
            else
            {
                await leaving.DisposeAsync();
                await remaining.EventAsync("OpponentConnection");
            }
            var ended = (await remaining.EventAsync("MatchEnded")).Read<MatchState>();
            Check.That(ended.Status == "finished" && ended.WinnerId == (whiteLeaves ? blackUser.Id : whiteUser.Id)
                && ended.EndReason == (logout ? "OpponentLeft" : "OpponentDisconnected")
                && ended.Version == started.Version + 1, "Departure did not award victory to the remaining player");
            Check.That(MatchResult.FromState(ended, ended.WinnerId)?.Title == "Chiến thắng", "Departure victory text missing");
            await Check.EventuallyAsync(() => fixture.Games.RoomCount == 0 && fixture.Games.OnlineCount == 1,
                "Departure cleanup failed");
            if (!logout)
            {
                await using var returned = await TestPeer.ConnectAsync(port);
                Check.Ok(await returned.SendAsync("Login", new LoginRequest(whiteLeaves ? "leave_white" : "leave_black", "Password123")));
            }
        }

        // Leaving before both Ready must not produce a winner.
        await using var pendingFixture = new ServerFixture();
        int pendingPort = await pendingFixture.Port;
        await using var a = await TestPeer.ConnectAsync(pendingPort);
        await using var b = await TestPeer.ConnectAsync(pendingPort);
        await a.RegisterAndLoginAsync("pending_white", pendingFixture.Mail);
        await b.RegisterAndLoginAsync("pending_black", pendingFixture.Mail);
        await a.SendAsync("FindMatch", new { });
        await b.SendAsync("FindMatch", new { });
        var pending = (await a.EventAsync("MatchFound")).Read<MatchState>();
        Check.Ok(await a.SendAsync("Ready", new MatchRequest(pending.MatchId)));
        await b.DisposeAsync();
        var aborted = (await a.EventAsync("MatchEnded")).Read<MatchState>();
        Check.That(aborted.Status == "aborted" && aborted.WinnerId is null, "Unstarted game awarded a winner");
    }

    public static async Task LostHeartbeatAndShutdownAsync()
    {
        await using (var fixture = new ServerFixture(new ServerOptions
        {
            Port = 0, HeartbeatInterval = TimeSpan.FromMilliseconds(100),
            IdleTimeout = TimeSpan.FromSeconds(2), ReadyTimeout = TimeSpan.FromSeconds(10)
        }, reconnectGrace: TimeSpan.FromMilliseconds(300)))
        {
            int port = await fixture.Port;
            await using var healthy = await TestPeer.ConnectAsync(port);
            var healthyUser = await healthy.RegisterAndLoginAsync("healthy_black", fixture.Mail);
            using var silent = new TcpClient();
            await silent.ConnectAsync("127.0.0.1", port);
            using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(10));
            var stream = silent.GetStream();
            await PacketCodec.ReadAsync(stream, timeout.Token);
            var receipt = (await RawRequestAsync(stream, "RequestRegistrationCode", new RegistrationCodeRequest("silent@example.test"), timeout.Token)).Read<RegistrationCodeReceipt>();
            var letter = await fixture.Mail.RegistrationAsync("silent@example.test");
            Check.Ok(await RawRequestAsync(stream, "Register", new RegisterRequest("silent_white", "silent@example.test", "Password123", receipt.VerificationId, letter.Code), timeout.Token));
            Check.Ok(await RawRequestAsync(stream, "Login", new LoginRequest("silent_white", "Password123"), timeout.Token));
            Check.Ok(await RawRequestAsync(stream, "FindMatch", new { }, timeout.Token));
            Check.Ok(await healthy.SendAsync("FindMatch", new { }));
            var matched = (await healthy.EventAsync("MatchFound")).Read<MatchState>();
            Check.Ok(await RawRequestAsync(stream, "Ready", new MatchRequest(matched.MatchId), timeout.Token));
            Check.Ok(await healthy.SendAsync("Ready", new MatchRequest(matched.MatchId)));
            // Keep TCP open but stop all application traffic/Pong, as with a silent network failure.
            await healthy.EventAsync("OpponentConnection");
            var ended = (await healthy.EventAsync("MatchEnded")).Read<MatchState>();
            Check.That(ended.Status == "finished" && ended.EndReason == "HeartbeatTimeout"
                && ended.WinnerId == healthyUser.Id, "Lost heartbeat did not award the connected opponent victory");
            await Check.EventuallyAsync(() => fixture.Games.RoomCount == 0 && fixture.Server.ConnectionCount == 1,
                "Timed-out player/room leaked");
            Check.Ok(await healthy.SendAsync("Ping", new { }));
        }

        await using var shutdown = new ServerFixture();
        await using var a = await TestPeer.ConnectAsync(await shutdown.Port);
        await using var b = await TestPeer.ConnectAsync(await shutdown.Port);
        await a.RegisterAndLoginAsync("shutdown_white", shutdown.Mail);
        await b.RegisterAndLoginAsync("shutdown_black", shutdown.Mail);
        await StartAsync(a, b);
        await shutdown.StopAsync();
        var stoppedA = (await a.EventAsync("MatchEnded")).Read<MatchState>();
        var stoppedB = (await b.EventAsync("MatchEnded")).Read<MatchState>();
        Check.That(stoppedA == stoppedB && stoppedA.Status == "aborted" && stoppedA.WinnerId is null
            && stoppedA.EndReason == "ServerShutdown", "Server shutdown was incorrectly scored as a forfeit");
        Check.That(a.Events.Count(e => e.Type == "MatchEnded") == 1 && b.Events.Count(e => e.Type == "MatchEnded") == 1,
            "Shutdown ended the same game multiple times");
    }

    public static Task ResultMessagesAsync()
    {
        var state = new MatchState("result", 3, "finished", new("white", "Alice", true), new("black", "Bob", true),
            new string('.', 64), "black", 1, DateTimeOffset.UtcNow, "Standard", "white", "Checkmate", true);
        var winner = MatchResult.FromState(state, "white");
        var loser = MatchResult.FromState(state, "black");
        Check.That(winner?.Title == "Chiến thắng" && winner.Message.Contains("Chiếu hết") && winner.Message.Contains("Alice"),
            "Victory notification missing winner/reason");
        Check.That(loser?.Title == "Thua cuộc" && loser.Message.StartsWith("Bạn thua"), "Defeat notification missing");
        Check.That(MatchResult.FromState(state with { WinnerId = null, EndReason = "Stalemate" }, "white")?.Title == "Hòa cờ",
            "Draw notification missing");
        Check.That(MatchResult.FromState(state with { Status = "aborted", WinnerId = null, EndReason = "ReadyTimeout" }, "white")?.Title == "Trận bị hủy",
            "Abort incorrectly displayed as a draw or win");
        Check.That(MatchResult.FromState(state with { Status = "active", EndReason = null }, "white") is null,
            "Active match had a result notification");
        return Task.CompletedTask;
    }

    private static async Task<MatchState> StartAsync(TestPeer white, TestPeer black)
    {
        Check.Ok(await white.SendAsync("FindMatch", new { }));
        Check.Ok(await black.SendAsync("FindMatch", new { }));
        var matched = (await white.EventAsync("MatchFound")).Read<MatchState>();
        Check.Ok(await white.SendAsync("Ready", new MatchRequest(matched.MatchId)));
        Check.Ok(await black.SendAsync("Ready", new MatchRequest(matched.MatchId)));
        return (await white.EventAsync("MatchStarted")).Read<MatchState>();
    }

    private static async Task<Packet> RawRequestAsync<T>(Stream stream, string type, T data, CancellationToken ct)
    {
        var request = Packet.Request(type, data);
        await PacketCodec.WriteAsync(stream, request, ct);
        while (await PacketCodec.ReadAsync(stream, ct) is { } packet)
            if (packet.Kind == "response" && packet.RequestId == request.RequestId) return packet;
        throw new IOException("Raw test peer disconnected before response");
    }

    private sealed class InitialPositionRules(ChessPosition initial) : IChessRules
    {
        private readonly StandardChessRules _rules = new();
        public string[] LegalMoves(ChessPosition p) => _rules.LegalMoves(p);
        public bool CanMate(ChessPosition p, bool white) => _rules.CanMate(p, white);
        public string Mode => _rules.Mode;
        public ChessPosition InitialPosition() => initial;
        public bool IsInCheck(ChessPosition position) => _rules.IsInCheck(position);
        public MoveOutcome TryMove(ChessPosition position, string from, string to, string? promotion) =>
            _rules.TryMove(position, from, to, promotion);
    }
}
