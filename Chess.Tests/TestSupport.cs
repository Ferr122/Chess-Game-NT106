using System.Collections.Concurrent;
using System.Diagnostics;
using System.Net;
using System.Security.Cryptography;
using System.Security.Cryptography.X509Certificates;
using System.Threading.Channels;
using ChessSever;
using ChessSever.Accounts;
using ChessSever.Game;
using ChessSever.Mail;
using ChessSever.Networking;
using ChessSever.Routing;
using ChessSever.Services;
using Shared;
using Shared.Networking;
using Shared.Protocol;

namespace Chess.Tests;

internal static class Check
{
    public static void That(bool value, string message)
    { if (!value) throw new InvalidOperationException(message); }

    public static void Ok(Packet reply) => That(reply.Ok == true, $"Expected OK for {reply.Type}, got {reply.Code}");
    public static void Error(Packet reply, string code) => That(reply.Ok == false && reply.Code == code,
        $"Expected {code} for {reply.Type}, got {reply.Code}");

    public static async Task EventuallyAsync(Func<bool> condition, string message, int timeoutMs = 4000)
    {
        var watch = Stopwatch.StartNew();
        while (!condition())
        {
            if (watch.ElapsedMilliseconds > timeoutMs) throw new InvalidOperationException(message);
            await Task.Delay(20);
        }
    }

    public static async Task ThrowsAsync<T>(Func<Task> action) where T : Exception
    {
        try { await action(); }
        catch (T) { return; }
        throw new InvalidOperationException($"Expected {typeof(T).Name}.");
    }

    public static async Task ServiceErrorAsync(Func<Task> action, string code)
    {
        try { await action(); }
        catch (ServiceException ex) { That(ex.Code == code, $"Expected {code}, got {ex.Code}"); return; }
        throw new InvalidOperationException($"Expected {code}.");
    }
}

internal sealed class CaptureMailSender : IMailSender
{
    private readonly Channel<ResetEmail> _sent = Channel.CreateUnbounded<ResetEmail>();
    public string Mode => "TestCapture";
    public bool IsAvailable => true;
    public Task SendResetAsync(ResetEmail email, CancellationToken ct)
    {
        _sent.Writer.TryWrite(email);
        return Task.CompletedTask;
    }
    public async Task<ResetEmail> NextAsync() =>
        await _sent.Reader.ReadAsync().AsTask().WaitAsync(TimeSpan.FromSeconds(5));
    public bool HasMessage => _sent.Reader.TryPeek(out _);
}

internal sealed class FailingMailSender : IMailSender
{
    public string Mode => "TestFailure";
    public bool IsAvailable => true;
    public Task SendResetAsync(ResetEmail email, CancellationToken ct) =>
        throw new IOException("Provider failure containing a secret should never be logged.");
}

internal sealed class ManualTime : TimeProvider
{
    private DateTimeOffset _now = new(2026, 12, 11, 12, 0, 0, TimeSpan.Zero);
    public override DateTimeOffset GetUtcNow() => _now;
    public void Advance(TimeSpan duration) => _now += duration;
}

internal sealed class TestPeer : IAsyncDisposable
{
    private readonly ConcurrentQueue<Packet> _events = new();
    public ChessConnection Connection { get; }
    public IReadOnlyCollection<Packet> Events => _events.ToArray();
    public string? DisconnectReason { get; private set; }

    private TestPeer(ChessConnection connection)
    {
        Connection = connection;
        connection.EventReceived += _events.Enqueue;
        connection.Disconnected += reason => DisconnectReason = reason;
        connection.Start();
    }

    public static async Task<TestPeer> ConnectAsync(int port, bool tls = false, string? pin = null,
        string host = "127.0.0.1") => new(await ChessConnection.ConnectAsync(host, port, tls, CancellationToken.None, pin));

    public Task<Packet> SendAsync<T>(string type, T data) => Connection.RequestAsync(type, data);

    public async Task<Packet> EventAsync(string type, Func<Packet, bool>? predicate = null)
    {
        Packet? found = null;
        await Check.EventuallyAsync(() =>
        {
            found = _events.FirstOrDefault(e => e.Type == type && (predicate?.Invoke(e) ?? true));
            return found is not null;
        }, $"Missing event {type}");
        return found!;
    }

    public async Task<UserInfo> RegisterAndLoginAsync(string name)
    {
        Check.Ok(await SendAsync("Register", new RegisterRequest(name, name + "@example.test", "Password123")));
        Packet login = await SendAsync("Login", new LoginRequest(name, "Password123"));
        Check.Ok(login);
        return login.Read<UserInfo>();
    }

    public ValueTask DisposeAsync() => Connection.DisposeAsync();
}

internal sealed class ServerFixture : IAsyncDisposable
{
    private readonly CancellationTokenSource _stop = new();
    private readonly string _directory = Path.Combine(Directory.GetCurrentDirectory(), ".local-data", "tests", Guid.NewGuid().ToString("N"));
    private readonly FileAccountStore _store;
    private readonly Task _run;
    public TcpGameServer Server { get; }
    public GameCoordinator Games { get; }
    public CaptureMailSender Mail { get; } = new();
    public List<string> Logs { get; } = [];
    public Task<int> Port => Server.Started;

    public ServerFixture(ServerOptions? options = null)
    {
        options ??= new ServerOptions { Port = 0 };
        _store = new(Path.Combine(_directory, "accounts.json"));
        var log = new ServerLog(line => { lock (Logs) Logs.Add(line); });
        var account = new AccountService(_store);
        var reset = new PasswordResetService(_store, Mail, log);
        Games = new(new ScriptedChessRules(), options.ReadyTimeout, log);
        var router = new PacketRouter(_store, account, reset, Games, log);
        Server = new(options, router, reset, Games, log);
        _run = Server.RunAsync(_stop.Token);
    }

    public async Task StopAsync()
    {
        _stop.Cancel();
        await _run.WaitAsync(TimeSpan.FromSeconds(8));
    }

    public async ValueTask DisposeAsync()
    {
        await StopAsync();
        _store.Dispose();
        _stop.Dispose();
        Directory.Delete(_directory, recursive: true);
    }
}

internal static class TestCertificate
{
    public static X509Certificate2 Create()
    {
        using RSA key = RSA.Create(2048);
        var request = new CertificateRequest("CN=localhost", key, HashAlgorithmName.SHA256, RSASignaturePadding.Pkcs1);
        var names = new SubjectAlternativeNameBuilder();
        names.AddDnsName("localhost");
        names.AddIpAddress(IPAddress.Loopback);
        request.CertificateExtensions.Add(names.Build());
        request.CertificateExtensions.Add(new X509KeyUsageExtension(X509KeyUsageFlags.DigitalSignature, true));
        request.CertificateExtensions.Add(new X509EnhancedKeyUsageExtension(new OidCollection
        {
            new Oid("1.3.6.1.5.5.7.3.1")
        }, true));
        using var generated = request.CreateSelfSigned(DateTimeOffset.UtcNow.AddMinutes(-1), DateTimeOffset.UtcNow.AddDays(1));
        // Schannel cannot use ephemeral private keys on some Windows builds. A normal PFX
        // import gives it a usable key container; no certificate is added to the trust store.
        string directory = Path.Combine(Directory.GetCurrentDirectory(), ".local-data", "tests", Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(directory);
        string path = Path.Combine(directory, "test.pfx");
        try
        {
            File.WriteAllBytes(path, generated.Export(X509ContentType.Pkcs12));
            return X509CertificateLoader.LoadPkcs12FromFile(path, (string?)null);
        }
        finally { Directory.Delete(directory, recursive: true); }
    }

    public static string Pin(X509Certificate2 certificate) => Convert.ToHexString(SHA256.HashData(certificate.RawData));
}
