using System.Text.Json;
using ChessSever;
using ChessSever.Accounts;
using Shared;

namespace Chess.Tests;

internal static class AccountTests
{
    public static async Task PersistenceAsync()
    {
        string directory = Path.Combine(Directory.GetCurrentDirectory(), ".local-data", "tests", Guid.NewGuid().ToString("N"));
        string path = Path.Combine(directory, "accounts.json");
        try
        {
            using (var store = new FileAccountStore(path))
            {
                var mail = new CaptureMailSender();
                var codes = new EmailCodeService(store, mail, new ServerLog(_ => { }));
                using var stop = new CancellationTokenSource();
                var worker = codes.RunMailWorkerAsync(stop.Token);
                var service = new AccountService(store, codes);
                try { await service.RegisterAsync(await mail.VerifiedAsync(codes, new("alice", "Alice@example.test", "Password123")), default); }
                finally { stop.Cancel(); await worker; }
                await Check.ServiceErrorAsync(() => service.RegisterAsync(new("ALICE", "new@example.test", "Password123"), default), "ACCOUNT_EXISTS");
                await Check.ServiceErrorAsync(() => store.CreateAsync(new("2", "bob", "alice@example.test", "", "", 1, ""), default), "ACCOUNT_EXISTS");
                await Check.ServiceErrorAsync(() => service.AuthenticateAsync(new("alice", "wrongpass1"), default), "INVALID_CREDENTIALS");
                await Check.ServiceErrorAsync(() => service.AuthenticateAsync(new("unknown", "Password123"), default), "INVALID_CREDENTIALS");
                await Check.ServiceErrorAsync(() => service.RegisterAsync(new("x", "bad", "123"), default), "BAD_INPUT");
            }
            using (var reloaded = new FileAccountStore(path))
            {
                var service = new AccountService(reloaded, new EmailCodeService(reloaded, new CaptureMailSender(), new ServerLog(_ => { })));
                Check.That((await service.AuthenticateAsync(new("ALICE", "Password123"), default)).Username == "alice", "Reload/case lookup failed");
                var account = (await reloaded.FindByEmailAsync("alice@example.test", default))!;
                Check.That(Convert.FromBase64String(account.Salt).Length == 16
                    && Convert.FromBase64String(account.PasswordHash).Length == 32, "Wrong password storage format");
                Check.That(!await reloaded.ReplacePasswordAsync(account, "wrong-stamp", default), "Stamp check failed");
            }
            string saved = await File.ReadAllTextAsync(path);
            Check.That(!saved.Contains("Password123"), "Plaintext password persisted");
            JsonDocument.Parse(saved).Dispose();
        }
        finally { Directory.Delete(directory, recursive: true); }
    }

    public static async Task RegistrationAsync()
    {
        await using var server = new ServerFixture();
        await using var peer = await TestPeer.ConnectAsync(await server.Port);
        var request = new RegisterRequest("verifyuser", "Verify@example.test", "Password123");
        Check.Error(await peer.SendAsync("Register", request), "INVALID_REGISTRATION_CODE");
        var reply = await peer.SendAsync("RequestRegistrationCode", new RegistrationCodeRequest(request.Email));
        Check.Ok(reply);
        var receipt = reply.Read<RegistrationCodeReceipt>();
        var letter = await server.Mail.RegistrationAsync(request.Email);
        Check.That(letter.To == "verify@example.test" && letter.Code.Length == 6 && letter.Code.All(char.IsAsciiDigit)
            && receipt is { ExpiresInSeconds: 300, ResendAfterSeconds: 60 } && !reply.Data.TryGetProperty("code", out _), "Invalid verification receipt");
        Check.Error(await peer.SendAsync("RequestRegistrationCode", new RegistrationCodeRequest(letter.To)), "REGISTRATION_COOLDOWN");
        var verified = request with { Code = letter.Code, VerificationId = receipt.VerificationId };
        Check.Error(await peer.SendAsync("Register", verified with { Email = "other@example.test" }), "INVALID_REGISTRATION_CODE");
        Check.Error(await peer.SendAsync("Register", verified with { Code = letter.Code == "000000" ? "111111" : "000000" }), "INVALID_REGISTRATION_CODE");
        Check.Error(await peer.SendAsync("ResetPassword", new ResetPasswordRequest(receipt.VerificationId, letter.Code, "Changed123")), "INVALID_RESET_CODE");
        Check.Error(await peer.SendAsync("Login", new LoginRequest(request.Username, request.Password)), "INVALID_CREDENTIALS");
        Check.Ok(await peer.SendAsync("Register", verified));
        Check.Error(await peer.SendAsync("Register", verified with { Username = "otheruser" }), "INVALID_REGISTRATION_CODE");
        Check.Ok(await peer.SendAsync("Login", new LoginRequest(request.Username, request.Password)));
    }

    public static async Task ResetOverTcpAsync()
    {
        await using var fixture = new ServerFixture();
        int port = await fixture.Port;
        await using var loggedIn = await TestPeer.ConnectAsync(port);
        await loggedIn.RegisterAndLoginAsync("resetuser", fixture.Mail);
        await using var requester = await TestPeer.ConnectAsync(port);
        var unknown = await requester.SendAsync("RequestPasswordReset", new ResetCodeRequest("not-there@example.test"));
        PacketResponseGuard(unknown);
        Check.That(!fixture.Mail.HasMessage, "Unknown email received a code");
        var reply = await requester.SendAsync("RequestPasswordReset", new ResetCodeRequest("resetuser@example.test"));
        PacketResponseGuard(reply);
        Check.That(!string.IsNullOrWhiteSpace(reply.Message) && reply.Message == unknown.Message,
            "Reset response differs by account existence");
        var receipt = reply.Read<ResetCodeReceipt>();
        var mail = await fixture.Mail.NextAsync();
        Check.That(mail.To == "resetuser@example.test" && mail.Code.Length == 6, "Wrong reset recipient/code");
        Check.That(!JsonSerializer.Serialize(reply).Contains(mail.Code), "Code leaked in TCP reply");
        Check.Error(await requester.SendAsync("RequestPasswordReset", new ResetCodeRequest("RESETUSER@example.test")), "RESET_COOLDOWN");
        string wrong = mail.Code == "000000" ? "111111" : "000000";
        Check.Error(await requester.SendAsync("ResetPassword", new ResetPasswordRequest(receipt.ResetId, wrong, "Changed123")), "INVALID_RESET_CODE");
        Check.Ok(await requester.SendAsync("ResetPassword", new ResetPasswordRequest(receipt.ResetId, mail.Code, "Changed123")));
        await loggedIn.EventAsync("SessionRevoked");
        await Check.EventuallyAsync(() => !loggedIn.Connection.IsConnected, "Password reset left old session active");
        Check.Error(await requester.SendAsync("ResetPassword", new ResetPasswordRequest(receipt.ResetId, mail.Code, "Changed456")), "INVALID_RESET_CODE");
        Check.Error(await requester.SendAsync("Login", new LoginRequest("resetuser", "Password123")), "INVALID_CREDENTIALS");
        Check.Ok(await requester.SendAsync("Login", new LoginRequest("resetuser", "Changed123")));
        lock (fixture.Logs)
            Check.That(!fixture.Logs.Any(line => line.Contains(mail.Code) || line.Contains("Password123") || line.Contains("Changed123")),
                "Sensitive values leaked into logs");
    }

    private static void PacketResponseGuard(global::Shared.Protocol.Packet packet)
    {
        Check.Ok(packet);
        Check.That(packet.Read<ResetCodeReceipt>().ResetId.Length == 48, "Missing opaque reset ID");
    }
}
