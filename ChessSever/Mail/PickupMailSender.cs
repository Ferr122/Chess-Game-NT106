using MimeKit;

namespace ChessSever.Mail;

// Explicit local demo option. The main program restricts this to a loopback listener.
public sealed class PickupMailSender(string directory) : IMailSender
{
    public string Mode => "LocalPickup";
    public bool IsAvailable => true;

    public async Task SendResetAsync(ResetEmail email, CancellationToken ct)
    {
        Directory.CreateDirectory(directory);
        var message = new MimeMessage();
        message.From.Add(new MailboxAddress("Online Chess Demo", "demo@localhost.invalid"));
        message.To.Add(MailboxAddress.Parse(email.To));
        message.Subject = "[LOCAL DEMO] Mã đặt lại mật khẩu";
        message.Body = new TextPart("plain")
        {
            Text = $"Mã: {email.Code}\nHết hạn: {email.ExpiresAt:O}\nĐây là email mô phỏng cục bộ."
        };
        string file = Path.Combine(directory, $"{DateTime.UtcNow:yyyyMMdd-HHmmss}-{Guid.NewGuid():N}.eml");
        await message.WriteToAsync(file, ct);
    }
}
