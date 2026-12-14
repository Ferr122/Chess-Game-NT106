using MailKit;
using MailKit.Net.Smtp;
using MailKit.Security;
using MimeKit;

namespace ChessSever.Mail;

public sealed record SmtpOptions(string Host, int Port, string From, string? Username,
    string? Password, bool SslOnConnect = false);

public sealed class SmtpMailSender(SmtpOptions options, Func<SmtpClient>? clientFactory = null) : IMailSender
{
    public string Mode => "Smtp";
    public bool IsAvailable => true;

    public async Task SendAsync(CodeEmail email, CancellationToken ct)
    {
        using var message = new MimeMessage();
        message.From.Add(new MailboxAddress("Online Chess NT106", options.From));
        message.To.Add(MailboxAddress.Parse(email.To));
        message.Subject = email.Subject + " Online Chess";
        message.Body = new TextPart("plain")
        {
            Text = $"{email.Subject} của bạn: {email.Code}\n\n"
                + $"Mã có hiệu lực đến {email.ExpiresAt:HH:mm:ss 'UTC' dd/MM/yyyy}, chỉ dùng một lần.\n"
                + "Nếu bạn không yêu cầu mã này, hãy bỏ qua email."
        };
        using var smtp = clientFactory?.Invoke() ?? new SmtpClient();
        smtp.Timeout = 15_000;
        await smtp.ConnectAsync(options.Host, options.Port,
            options.SslOnConnect ? SecureSocketOptions.SslOnConnect : SecureSocketOptions.StartTls, ct);
        if (!string.IsNullOrWhiteSpace(options.Username))
            await smtp.AuthenticateAsync(options.Username, options.Password
                ?? throw new InvalidOperationException("Thiếu mật khẩu SMTP."), ct);
        await smtp.SendAsync(message, ct);
        // The provider already accepted DATA. A dropped QUIT reply must not invalidate the code.
        try { await smtp.DisconnectAsync(true, ct); }
        catch (Exception ex) when (ex is IOException or ProtocolException or OperationCanceledException) { }
    }
}
