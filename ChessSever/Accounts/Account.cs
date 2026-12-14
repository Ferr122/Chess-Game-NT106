using Shared;

namespace ChessSever.Accounts;

public sealed record Account(string Id, string Username, string Email, string Salt,
    string PasswordHash, int Iterations, string SecurityStamp)
{
    public string Avatar { get; init; } = "♞";
    public UserInfo PublicInfo() => new(Id, Username, Avatar);
}

// Implement these operations with parameterized queries when the SQL module is available.
// Uniqueness and expectedStamp must be enforced atomically by the implementation.
public interface IAccountStore
{
    Task<Account?> FindByUsernameAsync(string username, CancellationToken ct);
    Task<Account?> FindByEmailAsync(string email, CancellationToken ct);
    Task CreateAsync(Account account, CancellationToken ct);
    Task<bool> ReplacePasswordAsync(Account replacement, string expectedStamp, CancellationToken ct);
    Task<PeoplePage> PeopleAsync(string id, PeopleRequest request, CancellationToken ct);
    Task ChangeFriendAsync(string id, string other, string action, CancellationToken ct);
    Task SetAvatarAsync(string id, string key, byte[]? photo, CancellationToken ct);
    Task<byte[]?> PhotoAsync(string key, CancellationToken ct);
}
