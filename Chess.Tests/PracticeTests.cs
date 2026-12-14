using ChessSever;
using ChessSever.Database;
using ChessSever.Game;
using ChessSever.Networking;
using ChessSever.Routing;
using ChessSever.Accounts;
using Microsoft.Data.SqlClient;
using Shared;

namespace Chess.Tests;

internal static class PracticeTests
{
    public static async Task LevelsAsync()
    {
        await using var server = new ServerFixture(engine: Environment.GetEnvironmentVariable("CHESS_STOCKFISH_PATH"));
        await using var peer = await TestPeer.ConnectAsync(await server.Port);
        var user = await peer.RegisterAndLoginAsync("trainee", server.Mail);
        Check.Error(await peer.SendAsync("StartPractice", new PracticeRequest("white", 5)), "BAD_INPUT");
        foreach (int level in Enumerable.Range(1, 4))
        {
            Check.Ok(await peer.SendAsync("StartPractice", new PracticeRequest("black", level)));
            var found = (await peer.EventAsync("MatchFound", p => p.Read<MatchState>().Level == level)).Read<MatchState>();
            Check.That(found.Black.UserId == user.Id && found.White.Ready && found.Mode == "practice", "Wrong seat");
            var request = new MatchRequest(found.MatchId);
            Check.Ok(await peer.SendAsync("Ready", request));
            var first = (await peer.EventAsync("MoveApplied", p => p.Read<MatchState>().MatchId == found.MatchId)).Read<MatchState>();
            Check.That(first is { Ply: 1, SideToMove: "black" } && first.LastMove != null, "Missing computer opening");
            Check.Error(await peer.SendAsync("Undo", new PracticeAction(first.MatchId, first.Version)), "NO_MOVE");
            Check.Ok(await peer.SendAsync("Resign", request));
            if (level != 4) continue;
            Check.Ok(await peer.SendAsync("Rematch", request));
            var next = (await peer.EventAsync("MatchFound", p => p.Read<MatchState>() is { Level: 4 } s && s.White.UserId == user.Id)).Read<MatchState>();
            var active = (await peer.SendAsync("Ready", new MatchRequest(next.MatchId))).Read<MatchState>();
            var moved = (await peer.SendAsync("Move", new MoveRequest(next.MatchId, active.Version, "e2", "e4"))).Read<MatchState>();
            var undone = (await peer.SendAsync("Undo", new PracticeAction(next.MatchId, moved.Version))).Read<MatchState>();
            Check.That(undone.Ply == 0 && undone.Board == active.Board, "Undo while thinking failed");
            Check.Ok(await peer.SendAsync("Move", new MoveRequest(next.MatchId, undone.Version, "d2", "d4")));
            var answer = (await peer.EventAsync("MoveApplied", p => p.Read<MatchState>() is { Ply: 2 } s && s.MatchId == next.MatchId)).Read<MatchState>();
            Check.That(answer.Board[27] == 'P' && answer.Board[12] == 'P', "Stale computer move after undo");
        }
    }

    public static async Task ArchiveAsync(TestPeer a, TestPeer b, ChessDatabase db, GameCoordinator games, ManualTime clock, SqlCommand cmd)
    {
        var before = (await a.SendAsync("Lobby", new { })).Read<LobbyInfo>();
        Check.Ok(await a.SendAsync("StartPractice", new PracticeRequest("white", 2)));
        var found = (await a.EventAsync("MatchFound", p => p.Read<MatchState>().Mode == "practice")).Read<MatchState>();
        var match = new MatchRequest(found.MatchId);
        var state = (await a.SendAsync("Ready", match)).Read<MatchState>();
        var action = new PracticeAction(state.MatchId, state.Version);
        var hint = (await a.SendAsync("Hint", action)).Read<MoveHint>();
        Check.That(state.LegalMoves.Split(' ').Contains(hint.Uci), "Invalid hint");
        clock.Advance(TimeSpan.FromSeconds(10));
        Check.Ok(await a.SendAsync("Move", new MoveRequest(state.MatchId, state.Version, "e2", "e4")));
        async Task<MatchState> Answer(int version) => (await a.EventAsync("MoveApplied", p => p.Read<MatchState>() is { Ply: 2 } s
            && s.MatchId == state.MatchId && s.Version > version)).Read<MatchState>();
        var first = await Answer(state.Version);
        Check.Error(await a.SendAsync("Undo", action), "OUT_OF_SYNC");
        var restored = (await a.SendAsync("Undo", new PracticeAction(state.MatchId, first.Version))).Read<MatchState>();
        Check.That(restored.Board == state.Board && restored.WhiteMs == 10000 && restored.Ply == 0 && restored.LastMove == null,
            "Undo lost clock or left a move behind");
        Check.Ok(await a.SendAsync("Move", new MoveRequest(state.MatchId, restored.Version, "d2", "d4")));
        var second = await Answer(restored.Version);
        Check.Ok(await a.SendAsync("Resign", match));
        await games.Archive.FlushAsync();
        var info = (await a.SendAsync("Lobby", new { })).Read<LobbyInfo>();
        Check.That(before.Me == info.Me && info.Games.Single(g => g.MatchId == state.MatchId) is { Mode: "practice", EloDelta: null,
            Result: "0-1", Black: "Máy (Trung bình)" }, "Practice affected standings or history");
        var replay = new ReplayRequest(state.MatchId);
        Check.Error(await b.SendAsync("Replay", replay), "NO_REPLAY");
        Check.Error(await b.SendAsync("Review", replay), "NO_REPLAY");

        // A new coordinator has no in-memory copy and must read the finished game from SQL.
        var options = new ServerOptions { Port = 0 };
        var log = new ServerLog(_ => { });
        var fresh = new GameCoordinator(new StandardChessRules(), options.ReadyTimeout, log, db);
        var reset = new EmailCodeService(db, new CaptureMailSender(), log);
        var router = new PacketRouter(db, new AccountService(db, reset), reset, fresh, log, engine: Environment.GetEnvironmentVariable("CHESS_STOCKFISH_PATH"));
        var server = new TcpGameServer(options, router, reset, fresh, log);
        using var stop = new CancellationTokenSource();
        var run = server.RunAsync(stop.Token);
        try
        {
            await using var peer = await TestPeer.ConnectAsync(await server.Started);
            Check.Ok(await peer.SendAsync("Login", new LoginRequest("testwhite", "Password123")));
            var saved = (await peer.SendAsync("Replay", replay)).Read<ReplayPage>();
            Check.That(saved.Count == 2 && saved.Moves[0].Uci == "d2d4" && saved.Moves[1] == second.LastMove, "SQL replay after undo");
            ReviewPage page;
            do
            {
                await Task.Delay(100);
                page = (await peer.SendAsync("Review", replay)).Read<ReviewPage>();
            } while (page.Status == "pending");
            Check.That(page.Scores.Length == 2, "Practice review failed");
            cmd.CommandText = "SELECT COUNT(*) FROM dbo.PracticeGames WHERE Analysis IS NOT NULL";
            Check.That(await cmd.ExecuteScalarAsync() is 1, "Practice analysis cache missing");
        }
        finally { stop.Cancel(); await run; }
    }
}
