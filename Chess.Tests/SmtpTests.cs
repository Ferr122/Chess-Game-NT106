using System.Net;
using System.Net.Security;
using System.Net.Sockets;
using System.Security.Cryptography;
using System.Security.Cryptography.X509Certificates;
using System.Text;
using ChessSever.Mail;
using MailKit.Net.Smtp;
using MimeKit;

namespace Chess.Tests;

internal static class SmtpTests
{
    public static async Task SendWithTlsAsync()
    {
        await SendWithTlsAsync(CodePurpose.Reset, "Mã đặt lại mật khẩu Online Chess");
        await SendWithTlsAsync(CodePurpose.Registration, "Mã xác nhận đăng ký Online Chess");
    }

    private static async Task SendWithTlsAsync(CodePurpose purpose, string subject)
    {
        using var certificate = TestCertificate.Create();
        var listener = new TcpListener(IPAddress.Loopback, 0);
        listener.Start();
        int port = ((IPEndPoint)listener.LocalEndpoint).Port;
        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(10));
        var received = new TaskCompletionSource<string>(TaskCreationOptions.RunContinuationsAsynchronously);
        Task server = ReceiveSmtpAsync(listener, certificate, received, timeout.Token);
        try
        {
            var sender = new SmtpMailSender(new("localhost", port, "chess@example.test", "smtp-test", "smtp-password"),
                () => new SmtpClient
                {
                    // Trust exactly this test server, without changing OS certificate trust.
                    ServerCertificateValidationCallback = (_, actual, _, _) => actual is not null
                        && CryptographicOperations.FixedTimeEquals(SHA256.HashData(actual.GetRawCertData()), SHA256.HashData(certificate.RawData))
                });
            await sender.SendAsync(new("alice@example.test", "012345", DateTimeOffset.UtcNow.AddMinutes(5), purpose), timeout.Token);
            string raw = await received.Task.WaitAsync(timeout.Token);
            using var input = new MemoryStream(Encoding.UTF8.GetBytes(raw));
            using var message = MimeMessage.Load(ParserOptions.Default, input, MimeContentStorage.Memory, timeout.Token);
            Check.That(message.To.Mailboxes.Single().Address == "alice@example.test", "SMTP sent to wrong recipient");
            Check.That(message.Subject == subject && message.TextBody?.Contains("012345") == true, "MIME/UTF-8 code message failed");
            await server;
        }
        finally { timeout.Cancel(); listener.Stop(); }
    }

    public static async Task RefusePlaintextAsync()
    {
        var listener = new TcpListener(IPAddress.Loopback, 0);
        listener.Start();
        int port = ((IPEndPoint)listener.LocalEndpoint).Port;
        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(5));
        Task server = Task.Run(async () =>
        {
            using var socket = await listener.AcceptTcpClientAsync(timeout.Token);
            await using var stream = socket.GetStream();
            using var reader = new StreamReader(stream, Encoding.ASCII, false, 1024, true);
            using var writer = new StreamWriter(stream, Encoding.ASCII, 1024, true) { AutoFlush = true, NewLine = "\r\n" };
            await writer.WriteLineAsync("220 localhost SMTP");
            Check.That((await reader.ReadLineAsync(timeout.Token))!.StartsWith("EHLO"), "Expected EHLO");
            await writer.WriteLineAsync("250 localhost");
            string? next = await reader.ReadLineAsync(timeout.Token);
            Check.That(next is null || next == "QUIT", "Credentials sent without TLS");
        });
        try
        {
            var sender = new SmtpMailSender(new("localhost", port, "chess@example.test", "smtp-test", "smtp-password"));
            await Check.ThrowsAsync<NotSupportedException>(() => sender.SendAsync(new("alice@example.test", "012345", DateTimeOffset.UtcNow), timeout.Token));
            await server;
        }
        finally { timeout.Cancel(); listener.Stop(); }
    }

    private static async Task ReceiveSmtpAsync(TcpListener listener, X509Certificate2 cert,
        TaskCompletionSource<string> received, CancellationToken ct)
    {
        using var client = await listener.AcceptTcpClientAsync(ct);
        await using var network = client.GetStream();
        using (var reader = new StreamReader(network, Encoding.ASCII, false, 1024, true))
        using (var writer = new StreamWriter(network, Encoding.ASCII, 1024, true) { AutoFlush = true, NewLine = "\r\n" })
        {
            await writer.WriteLineAsync("220 localhost SMTP test");
            Check.That((await reader.ReadLineAsync(ct))!.StartsWith("EHLO"), "Expected EHLO before TLS");
            await writer.WriteLineAsync("250-localhost\r\n250 STARTTLS");
            Check.That(await reader.ReadLineAsync(ct) == "STARTTLS", "Client did not request TLS");
            await writer.WriteLineAsync("220 Start TLS");
        }
        await using var tls = new SslStream(network, true);
        await tls.AuthenticateAsServerAsync(new SslServerAuthenticationOptions { ServerCertificate = cert }, ct);
        using var secureReader = new StreamReader(tls, Encoding.UTF8, false, 1024, true);
        using var secureWriter = new StreamWriter(tls, Encoding.ASCII, 1024, true) { AutoFlush = true, NewLine = "\r\n" };
        bool readingData = false;
        var body = new StringBuilder();
        while (await secureReader.ReadLineAsync(ct) is { } line)
        {
            if (readingData)
            {
                if (line == ".")
                {
                    readingData = false;
                    received.TrySetResult(body.ToString());
                    await secureWriter.WriteLineAsync("250 queued");
                }
                else body.AppendLine(line.StartsWith("..") ? line[1..] : line);
            }
            else if (line.StartsWith("EHLO")) await secureWriter.WriteLineAsync("250-localhost\r\n250 AUTH PLAIN");
            else if (line.StartsWith("AUTH PLAIN")) await secureWriter.WriteLineAsync("235 authenticated");
            else if (line.StartsWith("MAIL FROM") || line.StartsWith("RCPT TO")) await secureWriter.WriteLineAsync("250 OK");
            else if (line == "DATA") { readingData = true; await secureWriter.WriteLineAsync("354 End with dot"); }
            else if (line == "QUIT") { await secureWriter.WriteLineAsync("221 Bye"); return; }
            else throw new InvalidOperationException("Unexpected SMTP command in test.");
        }
    }
}
