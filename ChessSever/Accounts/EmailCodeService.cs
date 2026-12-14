using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using System.Threading.Channels;
using ChessSever.Mail;
using ChessSever.Services;
using Shared;

namespace ChessSever.Accounts;

public sealed record EmailCodeOptions
{
    public TimeSpan Lifetime { get; init; } = TimeSpan.FromMinutes(5);
    public TimeSpan ResendDelay { get; init; } = TimeSpan.FromMinutes(1);
    public TimeSpan DeliveryTimeout { get; init; } = TimeSpan.FromSeconds(20);
    public int MaxAttempts { get; init; } = 5;
    public int MaxChallenges { get; init; } = 512;
}

public sealed class EmailCodeService
{
    private sealed class Challenge(CodePurpose purpose, string email, Account? account, byte[] digest, DateTimeOffset expires)
    {
        public CodePurpose Purpose { get; } = purpose;
        public string Email { get; } = email;
        public Account? Account { get; } = account;
        public byte[] Digest { get; } = digest;
        public DateTimeOffset Expires { get; } = expires;
        public int Attempts { get; set; }
    }

    private sealed record Delivery(string Id, CodeEmail Email);
    private readonly IAccountStore _store;
    private readonly IMailSender _mail;
    private readonly EmailCodeOptions _options;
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

    public EmailCodeService(IAccountStore store, IMailSender mail, ServerLog log,
        EmailCodeOptions? options = null, TimeProvider? time = null)
    {
        _store = store;
        _mail = mail;
        _log = log;
        _options = options ?? new();
        _time = time ?? TimeProvider.System;
        _emailLimit = new(_time);
    }

    public async Task<RegistrationCodeReceipt> RequestRegistrationAsync(string? emailInput, CancellationToken ct)
    {
        string id = await IssueAsync(emailInput, CodePurpose.Registration, ct);
        return new(id, (int)_options.Lifetime.TotalSeconds, (int)_options.ResendDelay.TotalSeconds, _mail is PickupMailSender);
    }

    public async Task<ResetCodeReceipt> RequestResetAsync(string? emailInput, CancellationToken ct)
    {
        string id = await IssueAsync(emailInput, CodePurpose.Reset, ct);
        return new(id, (int)_options.Lifetime.TotalSeconds, (int)_options.ResendDelay.TotalSeconds);
    }

    private async Task<string> IssueAsync(string? emailInput, CodePurpose purpose, CancellationToken ct)
    {
        string email = AccountService.NormalizeEmail(emailInput);
        if (!_mail.IsAvailable)
            throw new ServiceException("MAIL_UNAVAILABLE", "Máy chủ chưa thể gửi thư. Vui lòng thử lại sau.");
        await _gate.WaitAsync(ct);
        try
        {
            bool registration = purpose == CodePurpose.Registration;
            if (!_emailLimit.Take($"{purpose}:{email}", 1, _options.ResendDelay))
                throw new ServiceException(registration ? "REGISTRATION_COOLDOWN" : "RESET_COOLDOWN",
                    "Vui lòng chờ một phút trước khi yêu cầu mã mới.");
            PruneExpired();
            if (_challenges.Count >= _options.MaxChallenges)
                throw new ServiceException("SERVER_BUSY", "Máy chủ đang bận. Vui lòng thử lại sau.");
            Account? account = await _store.FindByEmailAsync(email, ct);
            if (registration && account != null)
                throw new ServiceException("ACCOUNT_EXISTS", "Email đã được đăng ký. Hãy đăng nhập hoặc chọn Quên mật khẩu.");
            foreach (string old in _challenges.Where(x => x.Value.Purpose == purpose && x.Value.Email == email).Select(x => x.Key).ToArray())
                _challenges.Remove(old);
            string id = Convert.ToHexString(RandomNumberGenerator.GetBytes(24));
            string code = RandomNumberGenerator.GetInt32(1_000_000).ToString("D6", CultureInfo.InvariantCulture);
            DateTimeOffset expires = _time.GetUtcNow() + _options.Lifetime;
            _challenges[id] = new(purpose, email, account, Digest(id, code), expires);
            if ((registration || account != null) && !_deliveries.Writer.TryWrite(new(id, new(email, code, expires, purpose))))
            {
                _challenges.Remove(id);
                _log.Write($"{purpose}DeliveryRejected", code: "QueueFull");
                if (registration) throw new ServiceException("SERVER_BUSY", "Hàng đợi gửi thư đang đầy. Vui lòng thử lại sau.");
                // Keep the outward response generic even when a known recipient cannot be queued.
            }
            // Unknown emails receive the same response and a non-usable challenge.
            return id;
        }
        finally { _gate.Release(); }
    }

    // Called under _gate. Codes are bound to their purpose and, for signup, the exact normalized email.
    private Challenge Verify(string? id, string? code, CodePurpose purpose, string? email = null)
    {
        ServiceException Invalid() => new(purpose == CodePurpose.Reset ? "INVALID_RESET_CODE" : "INVALID_REGISTRATION_CODE",
            "Mã không đúng, đã hết hạn hoặc đã được sử dụng.");
        if (id is not { Length: 48 } || code is not { Length: 6 } || code.Any(c => !char.IsAsciiDigit(c))
            || !_challenges.TryGetValue(id, out var challenge) || challenge.Purpose != purpose) throw Invalid();
        if (challenge.Expires <= _time.GetUtcNow())
        {
            _challenges.Remove(id);
            throw Invalid();
        }
        if (!CryptographicOperations.FixedTimeEquals(challenge.Digest, Digest(id, code))
            || (purpose == CodePurpose.Registration ? challenge.Email != email : challenge.Account == null))
        {
            if (++challenge.Attempts >= _options.MaxAttempts) _challenges.Remove(id);
            throw Invalid();
        }
        return challenge;
    }

    public async Task VerifyRegistrationAsync(RegisterRequest request, CancellationToken ct)
    {
        string email = AccountService.NormalizeEmail(request.Email);
        await _gate.WaitAsync(ct);
        try
        {
            Verify(request.VerificationId, request.Code, CodePurpose.Registration, email);
            _challenges.Remove(request.VerificationId!);
        }
        finally { _gate.Release(); }
    }

    public async Task<string> CompleteResetAsync(ResetPasswordRequest request, CancellationToken ct)
    {
        AccountService.ValidatePassword(request.NewPassword);
        await _gate.WaitAsync(ct);
        try
        {
            var account = Verify(request.ResetId, request.Code, CodePurpose.Reset).Account!;
            var (salt, hash) = AccountService.Hash(request.NewPassword);
            Account replacement = account with
            {
                Salt = salt, PasswordHash = hash, Iterations = AccountService.PasswordIterations,
                SecurityStamp = Guid.NewGuid().ToString("N")
            };
            bool saved = await _store.ReplacePasswordAsync(replacement, account.SecurityStamp, ct);
            _challenges.Remove(request.ResetId);
            if (!saved) throw new ServiceException("INVALID_RESET_CODE", "Mã không còn hiệu lực.");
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
                    try { active = _challenges.TryGetValue(delivery.Id, out var item) && item.Expires > _time.GetUtcNow(); }
                    finally { _gate.Release(); }
                    if (!active) continue;
                    using var timeout = CancellationTokenSource.CreateLinkedTokenSource(ct);
                    timeout.CancelAfter(_options.DeliveryTimeout);
                    await _mail.SendAsync(delivery.Email, timeout.Token);
                    _log.Write($"{delivery.Email.Purpose}DeliveryAccepted", code: _mail.Mode);
                }
                catch (OperationCanceledException) when (ct.IsCancellationRequested) { break; }
                catch (Exception ex)
                {
                    // Provider messages can contain credentials/addresses; only log the exception type.
                    _log.Write($"{delivery.Email.Purpose}DeliveryFailed", code: ex.GetType().Name);
                    await _gate.WaitAsync(ct);
                    try { _challenges.Remove(delivery.Id); }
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

}
