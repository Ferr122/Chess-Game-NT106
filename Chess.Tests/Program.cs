using System.Diagnostics;

namespace Chess.Tests;

internal static class Program
{
    private static async Task<int> Main()
    {
        (string Name, Func<Task> Run)[] tests =
        [
            ("Azure player endpoint config and TLS fingerprint validation", DeploymentTests.ClientServerConfigAsync),
            ("Friends, profile visibility, presence and photo transfer", FeatureTests.SocialAsync),
            ("Lobby, moderation, draws, replay ownership and rematch", FeatureTests.MultiplayerAsync),
            ("Live boards, spectator lifecycle, privacy and final results", LiveTests.WatchAsync),
            ("Local player management, warnings, mute and release", LiveTests.MonitorAsync),
            ("10+0: independent clocks, disconnect and timeout cleanup", Phase3Tests.ClockAsync),
            ("10+0: timeout draw against a lone king", Phase3Tests.TimeoutDrawAsync),
            ("Queues, private invitations, expiry, color and rematch", Phase3Tests.RoomsAsync),
            ("OpenAI moderation and structured coaching with simulated HTTP", FeatureTests.ProviderAsync),
            ("Codec: fragmented/coalesced UTF-8, EOF, invalid lengths", ProtocolTests.CodecAsync),
            ("Outbox: FIFO, message/byte limits, no silent drop", ProtocolTests.OutboxAsync),
            ("TCP: 20-message burst, malformed packets, frame timeout", ProtocolTests.TcpBurstAndMalformedAsync),
            ("Accounts: durable hashes, uniqueness, invalid credentials", AccountTests.PersistenceAsync),
            ("Registration over TCP: email binding, purpose and one-time verification", AccountTests.RegistrationAsync),
            ("Premoves: pawn direction, chained preview, promotion, castling and cancellation", ChessRulesTests.PremovesAsync),
            ("Chess rules: legal moves, king safety and reference move counts", ChessRulesTests.LegalMovesAsync),
            ("Chess rules: castling, en passant and promotion", ChessRulesTests.SpecialMovesAsync),
            ("Chess rules: checkmate, escaping check, stalemate and material draw", ChessRulesTests.EndingsAsync),
            ("Rooms: ready, turns, versions, sync, chat isolation, resign", GameTests.RoomsAndStateAsync),
            ("Ten concurrent clients: five rooms and cleanup", GameTests.TenClientsAndCleanupAsync),
            ("Heartbeat, ready deadline and graceful shutdown", GameTests.TimeoutsAndShutdownAsync),
            ("Results over TCP: both mating colors, draw, cleanup and no overwritten result", MatchEndingTests.CheckmateOverTcpAsync),
            ("Resume: restore clock, turn and missing moves over TCP", MatchEndingTests.ResumeAsync),
            ("Departures: logout, grace expiry and unstarted match cancellation", MatchEndingTests.DeparturesAsync),
            ("Lost heartbeat forfeits; server shutdown cancels without a winner", MatchEndingTests.LostHeartbeatAndShutdownAsync),
            ("Result notifications: victory, defeat, draw and cancellation", MatchEndingTests.ResultMessagesAsync),
            ("TLS: trusted pin accepted, wrong/untrusted certificate rejected", GameTests.TlsAsync),
            ("Password reset over TCP: delivery, revocation, replay, new login", AccountTests.ResetOverTcpAsync),
            ("Reset codes: expiry, five attempts, replacement, atomic consumption", ResetTests.ExpiryAttemptsReplacementAsync),
            ("Mail: provider failures and missing configuration", ResetTests.DeliveryFailureAsync),
            ("Mail: local pickup writes an email", ResetTests.PickupAsync),
            ("SMTP: STARTTLS, AUTH and Vietnamese registration and reset emails", SmtpTests.SendWithTlsAsync),
            ("SMTP: refuse credentials if STARTTLS is unavailable", SmtpTests.RefusePlaintextAsync)
        ];
        bool engine = Environment.GetEnvironmentVariable("CHESS_STOCKFISH_PATH") is { Length: > 0 };
        if (engine)
            tests = [..tests, ("Stockfish levels, first move, rematch and undo during search", PracticeTests.LevelsAsync)];
        if (Environment.GetEnvironmentVariable("CHESS_TEST_SQL") is { Length: > 0 })
        {
            if (!engine) throw new InvalidOperationException("CHESS_TEST_SQL also requires CHESS_STOCKFISH_PATH for analysis tests.");
            tests = [..tests, ("Isolated SQL game archive, ratings and Stockfish analysis", FeatureTests.DatabaseAsync)];
        }
        int failed = 0;
        var total = Stopwatch.StartNew();
        foreach (var test in tests)
        {
            var watch = Stopwatch.StartNew();
            try
            {
                await test.Run().WaitAsync(TimeSpan.FromSeconds(30));
                Console.WriteLine($"PASS | {test.Name} | {watch.ElapsedMilliseconds} ms");
            }
            catch (Exception ex)
            {
                failed++;
                Console.WriteLine($"FAIL | {test.Name} | {ex}");
            }
        }
        Console.WriteLine($"{tests.Length - failed}/{tests.Length} passed in {total.Elapsed.TotalSeconds:F1}s.");
        return failed == 0 ? 0 : 1;
    }
}
