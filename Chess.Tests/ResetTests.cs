using ChessSever;
using ChessSever.Accounts;
using ChessSever.Mail;
using Shared;

namespace Chess.Tests;

internal static class ResetTests
{
    public static async Task ExpiryAttemptsReplacementAsync()
    {
        string directory = Path.Combine(Directory.GetCurrentDirectory(), ".local-data", "tests", Guid.NewGuid().ToString("N"));
        using var store = new FileAccountStore(Path.Combine(directory, "accounts.json"));
        using var stop = new CancellationTokenSource();
        var time = new ManualTime();
        var mail = new CaptureMailSender();
        var reset = new EmailCodeService(store, mail, new ServerLog(_ => { }), time: time);
        var service = new AccountService(store, reset);
        Task worker = reset.RunMailWorkerAsync(stop.Token);
        try
        {
            var request = new RegisterRequest("testuser", "test@example.test", "Password123");
            var original = await mail.VerifiedAsync(reset, request);
            time.Advance(TimeSpan.FromSeconds(61));
            var replacement = await mail.VerifiedAsync(reset, request);
            await Check.ServiceErrorAsync(() => service.RegisterAsync(original, default), "INVALID_REGISTRATION_CODE");
            time.Advance(TimeSpan.FromMinutes(5));
            await Check.ServiceErrorAsync(() => service.RegisterAsync(replacement, default), "INVALID_REGISTRATION_CODE");
            await service.RegisterAsync(await mail.VerifiedAsync(reset, request), default);
            var first = await reset.RequestResetAsync("test@example.test", default);
            var code1 = await mail.NextAsync();
            time.Advance(TimeSpan.FromSeconds(61));
            var second = await reset.RequestResetAsync("test@example.test", default);
            var code2 = await mail.NextAsync();
            await Check.ServiceErrorAsync(() => reset.CompleteResetAsync(new(first.ResetId, code1.Code, "Changed123"), default), "INVALID_RESET_CODE");
            string wrong = code2.Code == "000000" ? "111111" : "000000";
            for (int i = 0; i < 5; i++)
                await Check.ServiceErrorAsync(() => reset.CompleteResetAsync(new(second.ResetId, wrong, "Changed123"), default), "INVALID_RESET_CODE");
            await Check.ServiceErrorAsync(() => reset.CompleteResetAsync(new(second.ResetId, code2.Code, "Changed123"), default), "INVALID_RESET_CODE");
            time.Advance(TimeSpan.FromSeconds(61));
            var third = await reset.RequestResetAsync("test@example.test", default);
            var code3 = await mail.NextAsync();
            time.Advance(TimeSpan.FromMinutes(5));
            await Check.ServiceErrorAsync(() => reset.CompleteResetAsync(new(third.ResetId, code3.Code, "Changed123"), default), "INVALID_RESET_CODE");

            var fourth = await reset.RequestResetAsync("test@example.test", default);
            var code4 = await mail.NextAsync();
            int successes = 0;
            async Task CompleteOnce()
            {
                try
                {
                    await reset.CompleteResetAsync(new(fourth.ResetId, code4.Code, "Changed123"), default);
                    Interlocked.Increment(ref successes);
                }
                catch (ChessSever.Services.ServiceException ex) { Check.That(ex.Code == "INVALID_RESET_CODE", "Unexpected reset error"); }
            }
            await Task.WhenAll(CompleteOnce(), CompleteOnce());
            Check.That(successes == 1, "Reset code consumed more than once");
        }
        finally
        {
            stop.Cancel(); await worker;
            store.Dispose();
            Directory.Delete(directory, recursive: true);
        }
    }

    public static async Task DeliveryFailureAsync()
    {
        string directory = Path.Combine(Directory.GetCurrentDirectory(), ".local-data", "tests", Guid.NewGuid().ToString("N"));
        using var store = new FileAccountStore(Path.Combine(directory, "accounts.json"));
        await store.CreateAsync(new("delivery", "delivery", "delivery@example.test", "", "", 1, ""), default);
        var logs = new List<string>();
        var reset = new EmailCodeService(store, new FailingMailSender(),
            new ServerLog(line => { lock (logs) logs.Add(line); }));
        using var stop = new CancellationTokenSource();
        Task worker = reset.RunMailWorkerAsync(stop.Token);
        try
        {
            await reset.RequestResetAsync("delivery@example.test", default);
            await reset.RequestRegistrationAsync("signup@example.test", default);
            await Check.EventuallyAsync(() => { lock (logs) return logs.Any(x => x.Contains("ResetDeliveryFailed")) && logs.Any(x => x.Contains("RegistrationDeliveryFailed")); }, "Mail failure not observed");
            lock (logs) Check.That(!logs.Any(x => x.Contains("secret")), "Provider exception leaked");
            var disabled = new EmailCodeService(store, new DisabledMailSender(), new ServerLog(_ => { }));
            await Check.ServiceErrorAsync(() => disabled.RequestResetAsync("delivery@example.test", default), "MAIL_UNAVAILABLE");
            await Check.ServiceErrorAsync(() => disabled.RequestRegistrationAsync("signup@example.test", default), "MAIL_UNAVAILABLE");
        }
        finally { stop.Cancel(); await worker; store.Dispose(); Directory.Delete(directory, true); }
    }

    public static async Task PickupAsync()
    {
        string directory = Path.Combine(Directory.GetCurrentDirectory(), ".local-data", "tests", Guid.NewGuid().ToString("N"));
        try
        {
            var pickup = new PickupMailSender(directory);
            await pickup.SendAsync(new("alice@example.test", "123456", DateTimeOffset.UtcNow.AddMinutes(5)), default);
            string[] files = Directory.GetFiles(directory, "*.eml");
            Check.That(files.Length == 1, "Local mail was not written");
            string message = await File.ReadAllTextAsync(files[0]);
            Check.That(message.Contains("alice@example.test") && message.Contains("123456"), "Local mail content missing");
        }
        finally { if (Directory.Exists(directory)) Directory.Delete(directory, true); }
    }
}
