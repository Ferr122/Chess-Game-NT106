using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using System.Threading.Channels;
using ChessSever.Mail;
using ChessSever.Services;
using Shared;

namespace ChessSever.Accounts;

public sealed record ResetOptions
{
    public TimeSpan Lifetime { get; init; } = TimeSpan.FromMinutes(5);
    public TimeSpan ResendDelay { get; init; } = TimeSpan.FromMinutes(1);
    public TimeSpan DeliveryTimeout { get; init; } = TimeSpan.FromSeconds(20);
    public int MaxAttempts { get; init; } = 5;
    public int MaxChallenges { get; init; } = 512;
}

public sealed class PasswordResetService
{
    private sealed class Challenge(Account? account, byte[] digest, DateTimeOffset expires)
    {
        public Account? Account { get; } = account;
        public byte[] Digest { get; } = digest;
        public DateTimeOffset Expires { get; } = expires;
        public int Attempts { get; set; }
    }

    private sealed record Delivery(string ResetId, ResetEmail Email);
    private readonly IAccountStore _store;
    private readonly IMailSender _mail;
    private readonly ResetOptions _options;
    private readonly TimeProvider _time;
    private readonly ServerLog _log;
    private readonly SemaphoreSlim _gate = new(1, 1);
    private readonly Dictionary<string, Challenge> _challenges = [];
    private readonly AttemptLimiter _emailLimit;
    private readonly byte[] _hashKey = RandomNumberGenerator.GetBytes(32);
    private readonly Channel<Delivery> _deliveries = Channel.CreateBounded<Delivery>(new BoundedChannelOptions(32)
    {
        FullMode = BoundedChannelFullMode.Wait, SingleReader = true,
        AllowSynchronousContinuations = false
    });
    public string MailMode => _mail.Mode;

    public PasswordResetService(IAccountStore store, IMailSender mail, ServerLog log,
        ResetOptions? options = null, TimeProvider? time = null)
    {
        _store = store;
        _mail = mail;
        _log = log;
        _options = options ?? new();
        _time = time ?? TimeProvider.System;
        _emailLimit = new(_time);
    }

    public async Task<ResetCodeReceipt> RequestAsync(string? emailInput, CancellationToken ct)
    {
        string email = AccountService.NormalizeEmail(emailInput);
        if (!_mail.IsAvailable)
            throw new ServiceException("MAIL_UNAVAILABLE", "Chức năng gửi email chưa được cấu hình trên máy chủ.");
        await _gate.WaitAsync(ct);
        try
        {
            if (!_emailLimit.Take(email, 1, _options.ResendDelay))
                throw new ServiceException("RESET_COOLDOWN", "Vui lòng chờ một phút trước khi yêu cầu mã mới.");
            PruneExpired();
            if (_challenges.Count >= _options.MaxChallenges)
                throw new ServiceException("SERVER_BUSY", "Máy chủ đang bận. Vui lòng thử lại sau.");
            Account? account = await _store.FindByEmailAsync(email, ct);
            // Invalidate the earlier code for this account when a replacement is requested.
            if (account is not null)
                foreach (string old in _challenges.Where(x => x.Value.Account?.Id == account.Id).Select(x => x.Key).ToArray())
                    _challenges.Remove(old);
            string resetId = Convert.ToHexString(RandomNumberGenerator.GetBytes(24));
            string code = RandomNumberGenerator.GetInt32(1_000_000).ToString("D6", CultureInfo.InvariantCulture);
            DateTimeOffset expires = _time.GetUtcNow() + _options.Lifetime;
            _challenges[resetId] = new(account, Digest(resetId, code), expires);
            if (account is not null && !_deliveries.Writer.TryWrite(new(resetId, new(email, code, expires))))
            {
                _challenges.Remove(resetId);
                // Keep the outward response generic even when a known recipient cannot be queued.
                _log.Write("ResetDeliveryRejected", code: "QueueFull");
            }
            // Unknown emails receive the same response and a non-usable challenge.
            return new(resetId, (int)_options.Lifetime.TotalSeconds, (int)_options.ResendDelay.TotalSeconds);
        }
        finally { _gate.Release(); }
    }

    public async Task<string> CompleteAsync(ResetPasswordRequest request, CancellationToken ct)
    {
        AccountService.ValidatePassword(request.NewPassword);
        if (request.ResetId is not { Length: 48 } || request.Code is not { Length: 6 }
            || request.Code.Any(c => !char.IsAsciiDigit(c)))
            throw InvalidCode();
        await _gate.WaitAsync(ct);
        try
        {
            if (!_challenges.TryGetValue(request.ResetId, out var challenge)
                || challenge.Expires <= _time.GetUtcNow())
            {
                _challenges.Remove(request.ResetId);
                throw InvalidCode();
            }
            challenge.Attempts++;
            bool matches = CryptographicOperations.FixedTimeEquals(challenge.Digest, Digest(request.ResetId, request.Code));
            if (!matches || challenge.Account is null)
            {
                if (challenge.Attempts >= _options.MaxAttempts) _challenges.Remove(request.ResetId);
                throw InvalidCode();
            }
            var (salt, hash) = AccountService.Hash(request.NewPassword);
            Account replacement = challenge.Account with
            {
                Salt = salt, PasswordHash = hash, Iterations = AccountService.PasswordIterations,
                SecurityStamp = Guid.NewGuid().ToString("N")
            };
            bool saved = await _store.ReplacePasswordAsync(replacement, challenge.Account.SecurityStamp, ct);
            _challenges.Remove(request.ResetId);
            if (!saved) throw InvalidCode();
            // A correct code has now been consumed. Never auto-login the reset requester.
            foreach (string other in _challenges.Where(x => x.Value.Account?.Id == replacement.Id).Select(x => x.Key).ToArray())
                _challenges.Remove(other);
            return replacement.Id;
        }
        finally { _gate.Release(); }
    }

    public async Task RunMailWorkerAsync(CancellationToken ct)
    {
        try
        {
            await foreach (Delivery delivery in _deliveries.Reader.ReadAllAsync(ct))
            {
                try
                {
                    await _gate.WaitAsync(ct);
                    bool active;
                    try { active = _challenges.TryGetValue(delivery.ResetId, out var item) && item.Expires > _time.GetUtcNow(); }
                    finally { _gate.Release(); }
                    if (!active) continue;
                    using var timeout = CancellationTokenSource.CreateLinkedTokenSource(ct);
                    timeout.CancelAfter(_options.DeliveryTimeout);
                    await _mail.SendResetAsync(delivery.Email, timeout.Token);
                    _log.Write("ResetDeliveryAccepted", code: _mail.Mode);
                }
                catch (OperationCanceledException) when (ct.IsCancellationRequested) { break; }
                catch (Exception ex)
                {
                    // Provider messages can contain credentials/addresses; only log the exception type.
                    _log.Write("ResetDeliveryFailed", code: ex.GetType().Name);
                    await _gate.WaitAsync(ct);
                    try { _challenges.Remove(delivery.ResetId); }
                    finally { _gate.Release(); }
                }
            }
        }
        catch (OperationCanceledException) when (ct.IsCancellationRequested) { }
    }

    private void PruneExpired()
    {
        DateTimeOffset now = _time.GetUtcNow();
        foreach (string id in _challenges.Where(x => x.Value.Expires <= now).Select(x => x.Key).ToArray())
            _challenges.Remove(id);
    }

    private byte[] Digest(string id, string code) =>
        HMACSHA256.HashData(_hashKey, Encoding.UTF8.GetBytes(id + ":" + code));

    private static ServiceException InvalidCode() => new("INVALID_RESET_CODE", "Mã không đúng, đã hết hạn hoặc đã được sử dụng.");
}
