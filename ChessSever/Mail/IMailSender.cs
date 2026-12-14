namespace ChessSever.Mail;

public enum CodePurpose { Reset, Registration }
public sealed record CodeEmail(string To, string Code, DateTimeOffset ExpiresAt, CodePurpose Purpose = CodePurpose.Reset)
{
    public string Subject => Purpose == CodePurpose.Registration ? "Mã xác nhận đăng ký" : "Mã đặt lại mật khẩu";
}

public interface IMailSender
{
    string Mode { get; }
    bool IsAvailable { get; }
    Task SendAsync(CodeEmail email, CancellationToken ct);
}

public sealed class DisabledMailSender : IMailSender
{
    public string Mode => "Disabled";
    public bool IsAvailable => false;
    public Task SendAsync(CodeEmail email, CancellationToken ct) =>
        throw new InvalidOperationException("Chưa cấu hình SMTP.");
}
