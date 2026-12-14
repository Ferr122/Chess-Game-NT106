using System.Net.Mail;
using System.Security.Cryptography;
using ChessSever.Services;
using Shared;

namespace ChessSever.Accounts;

public sealed class AccountService(IAccountStore store, EmailCodeService codes)
{
    public const int PasswordIterations = 600_000;
    // Also used for unknown users, keeping the password-check work comparable.
    private readonly byte[] _dummySalt = RandomNumberGenerator.GetBytes(16);

    public async Task<UserInfo> RegisterAsync(RegisterRequest request, CancellationToken ct)
    {
        string username = request.Username?.Trim() ?? "";
        if (username.Length is < 3 or > 20 || username.Any(c => !char.IsAsciiLetterOrDigit(c) && c != '_'))
            throw new ServiceException("BAD_INPUT", "Tên đăng nhập gồm 3-20 chữ cái, số hoặc dấu gạch dưới.");
        string email = NormalizeEmail(request.Email);
        ValidatePassword(request.Password);
        if (await store.FindByUsernameAsync(username, ct) != null)
            throw new ServiceException("ACCOUNT_EXISTS", "Tên đăng nhập đã được sử dụng.");
        await codes.VerifyRegistrationAsync(request, ct);
        var (salt, hash) = Hash(request.Password);
        var account = new Account(Guid.NewGuid().ToString("N"), username, email, salt, hash,
            PasswordIterations, Guid.NewGuid().ToString("N"));
        await store.CreateAsync(account, ct);
        return account.PublicInfo();
    }

    public async Task<Account> AuthenticateAsync(LoginRequest request, CancellationToken ct)
    {
        string username = request.Username?.Trim() ?? "";
        if (username.Length is < 3 or > 20 || request.Password is null || request.Password.Length > 128)
            throw new ServiceException("INVALID_CREDENTIALS", "Tên đăng nhập hoặc mật khẩu không đúng.");
        var account = await store.FindByUsernameAsync(username, ct);
        byte[] actual = Rfc2898DeriveBytes.Pbkdf2(request.Password,
            account is null ? _dummySalt : Convert.FromBase64String(account.Salt),
            account?.Iterations ?? PasswordIterations, HashAlgorithmName.SHA256, 32);
        byte[] expected = account is null ? new byte[32] : Convert.FromBase64String(account.PasswordHash);
        if (!CryptographicOperations.FixedTimeEquals(actual, expected) || account is null)
            throw new ServiceException("INVALID_CREDENTIALS", "Tên đăng nhập hoặc mật khẩu không đúng.");
        return account;
    }

    public static string NormalizeEmail(string? value)
    {
        string email = value?.Trim() ?? "";
        if (email.Length is < 3 or > 254 || email.Contains('\r') || email.Contains('\n')
            || !MailAddress.TryCreate(email, out var parsed) || parsed.Address != email
            || !parsed.Host.Contains('.'))
            throw new ServiceException("BAD_INPUT", "Nhập địa chỉ thư điện tử theo mẫu ten@example.com.");
        return email.ToLowerInvariant();
    }

    public static void ValidatePassword(string? password)
    {
        if (password is null || password.Length is < 8 or > 128
            || !password.Any(char.IsLetter) || !password.Any(char.IsDigit))
            throw new ServiceException("BAD_INPUT", "Mật khẩu dài 8-128 ký tự, có ít nhất một chữ và một số.");
    }

    public static (string Salt, string Hash) Hash(string password)
    {
        byte[] salt = RandomNumberGenerator.GetBytes(16);
        byte[] hash = Rfc2898DeriveBytes.Pbkdf2(password, salt, PasswordIterations, HashAlgorithmName.SHA256, 32);
        return (Convert.ToBase64String(salt), Convert.ToBase64String(hash));
    }
}
