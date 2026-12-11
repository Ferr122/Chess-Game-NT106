using System.Diagnostics;

namespace Chess.Tests;

internal static class Program
{
    private static async Task<int> Main()
    {
        (string Name, Func<Task> Run)[] tests =
        [
            ("Codec: fragmented/coalesced UTF-8, EOF, invalid lengths", ProtocolTests.CodecAsync),
            ("Outbox: FIFO, message/byte limits, no silent drop", ProtocolTests.OutboxAsync),
            ("TCP: 20-message burst, malformed packets, frame timeout", ProtocolTests.TcpBurstAndMalformedAsync),
            ("Accounts: durable hashes, uniqueness, invalid credentials", AccountTests.PersistenceAsync),
            ("Rooms: ready, turns, versions, sync, chat isolation, resign", GameTests.RoomsAndStateAsync),
            ("Ten concurrent clients: five rooms and cleanup", GameTests.TenClientsAndCleanupAsync),
            ("Heartbeat, ready deadline and graceful shutdown", GameTests.TimeoutsAndShutdownAsync),
            ("TLS: trusted pin accepted, wrong/untrusted certificate rejected", GameTests.TlsAsync),
            ("Password reset over TCP: delivery, revocation, replay, new login", AccountTests.ResetOverTcpAsync),
            ("Reset codes: expiry, five attempts, replacement, atomic consumption", ResetTests.ExpiryAttemptsReplacementAsync),
            ("Mail: provider failures and missing configuration", ResetTests.DeliveryFailureAsync),
            ("Mail: local pickup writes an email", ResetTests.PickupAsync),
            ("SMTP: STARTTLS, AUTH and Vietnamese reset email", SmtpTests.SendWithTlsAsync),
            ("SMTP: refuse credentials if STARTTLS is unavailable", SmtpTests.RefusePlaintextAsync)
        ];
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
