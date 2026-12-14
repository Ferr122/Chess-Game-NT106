using ChessSever.Game;
using Shared;

namespace Chess.Tests;

internal static class Phase3Tests
{
    private static async Task<MatchState> StartAsync(TestPeer a, TestPeer b, CaptureMailSender mail)
    {
        await a.RegisterAndLoginAsync("clockwhite", mail);
        await b.RegisterAndLoginAsync("clockblack", mail);
        Check.Ok(await a.SendAsync("FindMatch", new FindMatchRequest()));
        Check.Ok(await b.SendAsync("FindMatch", new FindMatchRequest()));
        var found = (await a.EventAsync("MatchFound")).Read<MatchState>();
        Check.That(found.TurnStartedMs == 0, "Clock started before ready");
        var match = new MatchRequest(found.MatchId);
        Check.Ok(await a.SendAsync("Ready", match));
        return (await b.SendAsync("Ready", match)).Read<MatchState>();
    }

    public static async Task ClockAsync()
    {
        var time = new ManualTime();
        await using var server = new ServerFixture(clock: time);
        await using var a = await TestPeer.ConnectAsync(await server.Port);
        await using var b = await TestPeer.ConnectAsync(await server.Port);
        var start = await StartAsync(a, b, server.Mail);
        time.Advance(TimeSpan.FromMilliseconds(599999));
        var first = (await a.SendAsync("Move", new MoveRequest(start.MatchId, start.Version, "e2", "e4"))).Read<MatchState>();
        Check.That(first.WhiteMs == 599999 && first.BlackMs == 0, "White clock incorrectly charged");
        time.Advance(TimeSpan.FromSeconds(42));
        var second = (await b.SendAsync("Move", new MoveRequest(start.MatchId, first.Version, "e7", "e5"))).Read<MatchState>();
        Check.That(second.WhiteMs == 599999 && second.BlackMs == 42000, "Black clock incorrectly charged");
        await a.Connection.DisposeAsync();
        await b.EventAsync("OpponentConnection");
        time.Advance(TimeSpan.FromMilliseconds(1));
        var end = (await b.EventAsync("MatchEnded")).Read<MatchState>();
        Check.That(end is { EndReason: "Timeout", WhiteMs: 600000, BlackMs: 42000, TurnStartedMs: 0 }
            && end.WinnerId == start.Black.UserId, "Timeout while disconnected");
        server.Games.CheckTimeouts();
        var snapshot = (await b.SendAsync("GetState", new MatchRequest(start.MatchId))).Read<MatchState>();
        Check.That(end == snapshot && server.Games.RoomCount == 0 && b.Events.Count(e => e.Type == "MatchEnded") == 1,
            "Duplicated or changed timeout result");
    }

    private sealed class LoneKingRules : IChessRules
    {
        public string[] LegalMoves(ChessPosition p) => new StandardChessRules().LegalMoves(p);
        public bool IsInCheck(ChessPosition p) => new StandardChessRules().IsInCheck(p);
        public bool CanMate(ChessPosition p, bool white) => new StandardChessRules().CanMate(p, white);
        public string Mode => "Standard";
        public ChessPosition InitialPosition() => new("KQ" + new string('.', 61) + "k", "white", 0);
        public MoveOutcome TryMove(ChessPosition position, string from, string to, string? promotion) =>
            new StandardChessRules().TryMove(position, from, to, promotion);
    }

    public static async Task TimeoutDrawAsync()
    {
        var time = new ManualTime();
        await using var server = new ServerFixture(rules: new LoneKingRules(), clock: time);
        await using var a = await TestPeer.ConnectAsync(await server.Port);
        await using var b = await TestPeer.ConnectAsync(await server.Port);
        var start = await StartAsync(a, b, server.Mail);
        time.Advance(TimeSpan.FromSeconds(601));
        await a.SendAsync("Move", new MoveRequest(start.MatchId, start.Version, "b1", "b2"));
        var end = (await b.EventAsync("MatchEnded")).Read<MatchState>();
        Check.That(end is { EndReason: "TimeoutDraw", WinnerId: null, WhiteMs: 600000, Ply: 0 }, "Late move or incorrect draw");
    }

    public static async Task RoomsAsync()
    {
        var time = new ManualTime();
        await using var server = new ServerFixture(clock: time);
        await using var a = await TestPeer.ConnectAsync(await server.Port);
        await using var b = await TestPeer.ConnectAsync(await server.Port);
        var host = await a.RegisterAndLoginAsync("roomhost", server.Mail);
        await b.RegisterAndLoginAsync("roomguest", server.Mail);
        Check.Ok(await a.SendAsync("FindMatch", new FindMatchRequest("casual")));
        Check.Ok(await b.SendAsync("FindMatch", new FindMatchRequest("ranked")));
        Check.That(server.Games.RoomCount == 0, "Mixed casual and ranked");
        Check.Error(await a.SendAsync("CreateRoom", new CreateRoomRequest()), "ALREADY_WAITING");
        foreach (var peer in new[] { a, b }) Check.Ok(await peer.SendAsync("CancelMatch", new { }));
        async Task<RoomCode> Create() => (await a.SendAsync("CreateRoom", new CreateRoomRequest("black"))).Read<RoomCode>();
        var closed = await Create();
        Check.Ok(await a.SendAsync("CancelMatch", new { }));
        Check.Error(await b.SendAsync("JoinRoom", closed), "NO_ROOM");
        var expired = await Create();
        time.Advance(TimeSpan.FromMinutes(5));
        await a.EventAsync("RoomExpired");
        Check.Error(await b.SendAsync("JoinRoom", expired), "NO_ROOM");
        var code = await Create();
        Check.That(code.Code.Length == 6, "Invite length");
        Check.Ok(await b.SendAsync("JoinRoom", new RoomCode(" " + code.Code.ToLowerInvariant() + " ")));
        var found = (await a.EventAsync("MatchFound")).Read<MatchState>();
        Check.That(found.Mode == "private" && found.Black.UserId == host.Id, "Private color or mode");
        var match = new MatchRequest(found.MatchId);
        foreach (var peer in new[] { a, b }) Check.Ok(await peer.SendAsync("Ready", match));
        Check.Ok(await a.SendAsync("Resign", match));
        foreach (var peer in new[] { a, b }) Check.Ok(await peer.SendAsync("Rematch", match));
        var next = (await a.EventAsync("MatchFound", p => p.Read<MatchState>().MatchId != found.MatchId)).Read<MatchState>();
        Check.That(next.Mode == "private" && next.White.UserId == host.Id, "Rematch lost mode or did not swap colors");
    }
}
