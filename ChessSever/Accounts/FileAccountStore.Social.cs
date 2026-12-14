using System.Text.Json;
using ChessSever.Services;
using Shared;
using Shared.Protocol;

namespace ChessSever.Accounts;

public sealed partial class FileAccountStore
{
    private sealed record LocalRelation(string First, string Second, string Sender, bool Accepted);
    private readonly List<LocalRelation> _relations = [];
    private string SocialPath => Path.Combine(Path.GetDirectoryName(_path)!, "social.json");
    private string PhotoDirectory => Path.Combine(Path.GetDirectoryName(_path)!, "avatars");

    private void LoadSocial()
    {
        if (File.Exists(SocialPath)) _relations.AddRange(JsonSerializer.Deserialize<LocalRelation[]>(File.ReadAllText(SocialPath), PacketCodec.Json) ?? []);
    }

    public async Task<PeoplePage> PeopleAsync(string id, PeopleRequest request, CancellationToken ct)
    {
        await _gate.WaitAsync(ct);
        try
        {
            var rows = _accounts.Where(a => a.Id != id || request.Tab == "profile").Select(a =>
            {
                var relation = _relations.Find(f => f.First == Min(id, a.Id) && f.Second == Max(id, a.Id));
                string state = a.Id == id ? "self" : relation is null ? "none" : relation.Accepted ? "friend" : relation.Sender == id ? "sent" : "received";
                return new Person(a.Username, a.Avatar, 1200, state);
            });
            IEnumerable<Person> selected = request.Tab switch
            {
                "friends" => rows.Where(p => p.Relation == "friend"),
                "requests" => rows.Where(p => p.Relation is "received" or "sent"),
                "search" => rows.Where(p => p.Username.Contains(request.Search, StringComparison.OrdinalIgnoreCase)),
                "profile" => rows.Where(a => a.Username.Equals(request.Search, StringComparison.OrdinalIgnoreCase)),
                _ => throw new ServiceException("BAD_INPUT", "Mục danh sách không hợp lệ.")
            };
            Person[] result = selected.OrderBy(p => p.Username, StringComparer.OrdinalIgnoreCase).Skip(request.Offset)
                .Take(PeoplePage.Size + 1).ToArray();
            int incoming = _relations.Count(f => f.Second == id && f.Sender == f.First && !f.Accepted)
                + _relations.Count(f => f.First == id && f.Sender == f.Second && !f.Accepted);
            return new(result.Take(PeoplePage.Size).ToArray(), incoming, result.Length > PeoplePage.Size);
        }
        finally { _gate.Release(); }
    }

    public async Task ChangeFriendAsync(string id, string other, string action, CancellationToken ct)
    {
        await _gate.WaitAsync(ct);
        try
        {
            string a = Min(id, other), b = Max(id, other);
            List<LocalRelation> next = [.._relations];
            int index = _relations.FindIndex(f => f.First == a && f.Second == b);
            LocalRelation? relation = index >= 0 ? _relations[index] : null;
            if (action == "send" && relation is null) next.Add(new(a, b, id, false));
            else if (action == "accept" && relation is { Accepted: false } && relation.Sender != id)
                next[index] = relation with { Accepted = true };
            else if ((action == "remove" && relation is { Accepted: true })
                || (action == "cancel" && relation is { Accepted: false } && relation.Sender == id)
                || (action == "decline" && relation is { Accepted: false } && relation.Sender != id))
                next.RemoveAt(index);
            else throw new ServiceException("BAD_RELATION", "Lời mời hoặc quan hệ bạn bè không còn hợp lệ.");
            await File.WriteAllTextAsync(SocialPath + ".tmp", JsonSerializer.Serialize(next, PacketCodec.Json), ct);
            File.Move(SocialPath + ".tmp", SocialPath, true);
            _relations.Clear();
            _relations.AddRange(next);
        }
        finally { _gate.Release(); }
    }

    public async Task SetAvatarAsync(string id, string key, byte[]? photo, CancellationToken ct)
    {
        await _gate.WaitAsync(ct);
        try
        {
            int index = _accounts.FindIndex(a => a.Id == id);
            if (index < 0) throw new ServiceException("AUTH_REQUIRED", "Đăng nhập lại để tiếp tục.");
            if (photo is not null)
            {
                Directory.CreateDirectory(PhotoDirectory);
                await File.WriteAllBytesAsync(Path.Combine(PhotoDirectory, key + ".jpg"), photo, ct);
            }
            string old = _accounts[index].Avatar;
            List<Account> next = [.._accounts];
            next[index] = next[index] with { Avatar = key };
            await SaveAsync(next, ct);
            _accounts = next;
            if (Avatars.IsPhoto(old)) File.Delete(Path.Combine(PhotoDirectory, old + ".jpg"));
        }
        finally { _gate.Release(); }
    }

    public async Task<byte[]?> PhotoAsync(string key, CancellationToken ct)
    {
        string path = Path.Combine(PhotoDirectory, key + ".jpg");
        return File.Exists(path) ? await File.ReadAllBytesAsync(path, ct) : null;
    }

    private static string Min(string a, string b) => string.CompareOrdinal(a, b) < 0 ? a : b;
    private static string Max(string a, string b) => string.CompareOrdinal(a, b) > 0 ? a : b;
}
