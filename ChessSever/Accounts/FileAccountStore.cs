using System.Text.Json;
using ChessSever.Services;
using Shared.Protocol;

namespace ChessSever.Accounts;

// Local durable adapter for independent TCP testing. One server process owns this file.
public sealed partial class FileAccountStore : IAccountStore, IDisposable
{
    private readonly string _path;
    private readonly SemaphoreSlim _gate = new(1, 1);
    private List<Account> _accounts;

    public FileAccountStore(string path)
    {
        _path = Path.GetFullPath(path);
        Directory.CreateDirectory(Path.GetDirectoryName(_path)!);
        _accounts = File.Exists(_path)
            ? JsonSerializer.Deserialize<List<Account>>(File.ReadAllText(_path), PacketCodec.Json)
                ?? throw new InvalidDataException("File tài khoản không hợp lệ.")
            : [];
        LoadSocial();
    }

    public async Task<Account?> FindByUsernameAsync(string username, CancellationToken ct)
    {
        await _gate.WaitAsync(ct);
        try { return _accounts.Find(a => a.Username.Equals(username, StringComparison.OrdinalIgnoreCase)); }
        finally { _gate.Release(); }
    }

    public async Task<Account?> FindByEmailAsync(string email, CancellationToken ct)
    {
        await _gate.WaitAsync(ct);
        try { return _accounts.Find(a => a.Email.Equals(email, StringComparison.OrdinalIgnoreCase)); }
        finally { _gate.Release(); }
    }

    public async Task CreateAsync(Account account, CancellationToken ct)
    {
        await _gate.WaitAsync(ct);
        try
        {
            if (_accounts.Any(a => a.Username.Equals(account.Username, StringComparison.OrdinalIgnoreCase)
                || a.Email.Equals(account.Email, StringComparison.OrdinalIgnoreCase)))
                throw new ServiceException("ACCOUNT_EXISTS", "Tên đăng nhập hoặc địa chỉ thư điện tử đã được sử dụng.");
            List<Account> next = [.. _accounts, account];
            await SaveAsync(next, ct);
            _accounts = next;
        }
        finally { _gate.Release(); }
    }

    public async Task<bool> ReplacePasswordAsync(Account replacement, string expectedStamp, CancellationToken ct)
    {
        await _gate.WaitAsync(ct);
        try
        {
            int index = _accounts.FindIndex(a => a.Id == replacement.Id && a.SecurityStamp == expectedStamp);
            if (index < 0) return false;
            List<Account> next = [.. _accounts];
            next[index] = replacement with { Avatar = next[index].Avatar };
            await SaveAsync(next, ct);
            _accounts = next;
            return true;
        }
        finally { _gate.Release(); }
    }

    private async Task SaveAsync(List<Account> accounts, CancellationToken ct)
    {
        string temp = _path + ".tmp";
        try
        {
            await File.WriteAllTextAsync(temp, JsonSerializer.Serialize(accounts, PacketCodec.Json), ct);
            File.Move(temp, _path, overwrite: true);
        }
        finally { if (File.Exists(temp)) File.Delete(temp); }
    }

    public void Dispose() => _gate.Dispose();
}
