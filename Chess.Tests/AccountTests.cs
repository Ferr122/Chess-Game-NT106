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
                var service = new AccountService(store);
                await service.RegisterAsync(new("alice", "Alice@example.test", "Password123"), default);
                await Check.ServiceErrorAsync(() => service.RegisterAsync(new("ALICE", "new@example.test", "Password123"), default), "ACCOUNT_EXISTS");
                await Check.ServiceErrorAsync(() => service.RegisterAsync(new("bob", "alice@example.test", "Password123"), default), "ACCOUNT_EXISTS");
                await Check.ServiceErrorAsync(() => service.AuthenticateAsync(new("alice", "wrongpass1"), default), "INVALID_CREDENTIALS");
                await Check.ServiceErrorAsync(() => service.AuthenticateAsync(new("unknown", "Password123"), default), "INVALID_CREDENTIALS");
                await Check.ServiceErrorAsync(() => service.RegisterAsync(new("x", "bad", "123"), default), "BAD_INPUT");
            }
            using (var reloaded = new FileAccountStore(path))
            {
                var service = new AccountService(reloaded);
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

    public static async Task ResetOverTcpAsync()
    {
        await using var fixture = new ServerFixture();
        int port = await fixture.Port;
        await using var loggedIn = await TestPeer.ConnectAsync(port);
        await loggedIn.RegisterAndLoginAsync("resetuser");
        await using var requester = await TestPeer.ConnectAsync(port);
        PacketResponseGuard(await requester.SendAsync("RequestPasswordReset", new ResetCodeRequest("not-there@example.test")));
        Check.That(!fixture.Mail.HasMessage, "Unknown email received a code");
        var reply = await requester.SendAsync("RequestPasswordReset", new ResetCodeRequest("resetuser@example.test"));
        PacketResponseGuard(reply);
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

    private static void PacketResponseGuard(Shared.Protocol.Packet packet)
    {
        Check.Ok(packet);
        Check.That(packet.Read<ResetCodeReceipt>().ResetId.Length == 48, "Missing opaque reset ID");
        Check.That(packet.Message!.StartsWith("Nếu email đã đăng ký"), "Reset response reveals account existence");
    }
}
