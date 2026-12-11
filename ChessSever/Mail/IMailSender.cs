namespace ChessSever.Mail;

public sealed record ResetEmail(string To, string Code, DateTimeOffset ExpiresAt);

public interface IMailSender
{
    string Mode { get; }
    bool IsAvailable { get; }
    Task SendResetAsync(ResetEmail email, CancellationToken ct);
}

public sealed class DisabledMailSender : IMailSender
{
    public string Mode => "Disabled";
    public bool IsAvailable => false;
    public Task SendResetAsync(ResetEmail email, CancellationToken ct) =>
        throw new InvalidOperationException("Chưa cấu hình SMTP.");
}
