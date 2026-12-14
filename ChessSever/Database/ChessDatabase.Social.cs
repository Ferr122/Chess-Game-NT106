using ChessSever.Services;
using Shared;

namespace ChessSever.Database;

public sealed partial class ChessDatabase
{
    public Task<PeoplePage> PeopleAsync(string id, PeopleRequest request, CancellationToken ct) => Query<PeoplePage>("""
        SELECT COUNT(*) FROM dbo.Friendships WHERE @id IN (FirstId,SecondId) AND SenderId<>@id AND Accepted=0;
        SELECT a.Id,a.Username,COALESCE(a.AvatarUrl,N'♞'),a.Elo,
            CASE WHEN a.Id=@id THEN 'self' WHEN f.Accepted=1 THEN 'friend' WHEN f.SenderId=@id THEN 'sent'
                 WHEN f.SenderId IS NOT NULL THEN 'received' ELSE 'none' END
        FROM dbo.Accounts a LEFT JOIN dbo.Friendships f ON
            (f.FirstId=@id AND f.SecondId=a.Id) OR (f.FirstId=a.Id AND f.SecondId=@id)
        WHERE (@tab='profile' AND a.Username=@search) OR (a.Id<>@id AND
            ((@tab='search' AND CHARINDEX(@search,a.Username)>0) OR (@tab='friends' AND f.Accepted=1)
            OR (@tab='requests' AND f.Accepted=0)))
        ORDER BY a.Username OFFSET @offset ROWS FETCH NEXT @take ROWS ONLY;
        """, async c =>
        {
            using var r = await c.ExecuteReaderAsync(ct);
            await r.ReadAsync(ct);
            int incoming = r.GetInt32(0);
            await r.NextResultAsync(ct);
            List<Person> people = [];
            while (await r.ReadAsync(ct)) people.Add(new(r.GetString(1), r.GetString(2), r.GetInt32(3), r.GetString(4)));
            return new(people.Take(PeoplePage.Size).ToArray(), incoming, people.Count > PeoplePage.Size);
        }, ct, ("id", id), ("tab", request.Tab), ("search", request.Search), ("offset", request.Offset), ("take", PeoplePage.Size + 1));

    public async Task ChangeFriendAsync(string id, string other, string action, CancellationToken ct)
    {
        bool first = string.CompareOrdinal(id, other) < 0;
        int changed = await Query("""
            SET XACT_ABORT ON;
            BEGIN TRANSACTION;
            DECLARE @sender CHAR(32), @accepted BIT, @changed INT=0;
            SELECT @sender=SenderId,@accepted=Accepted FROM dbo.Friendships WITH (UPDLOCK,HOLDLOCK)
                WHERE FirstId=@a AND SecondId=@b;
            IF @action='send' AND @sender IS NULL
            BEGIN
                INSERT dbo.Friendships(FirstId,SecondId,SenderId) VALUES(@a,@b,@id);
                SET @changed=1;
            END
            ELSE IF @action='accept' AND @accepted=0 AND @sender<>@id
            BEGIN
                UPDATE dbo.Friendships SET Accepted=1 WHERE FirstId=@a AND SecondId=@b;
                SET @changed=1;
            END
            ELSE IF (@action='remove' AND @accepted=1) OR (@action='cancel' AND @accepted=0 AND @sender=@id)
                 OR (@action='decline' AND @accepted=0 AND @sender<>@id)
            BEGIN
                DELETE FROM dbo.Friendships WHERE FirstId=@a AND SecondId=@b;
                SET @changed=1;
            END;
            COMMIT;
            SELECT @changed;
            """, async c => (int)(await c.ExecuteScalarAsync(ct))!, ct,
            ("id", id), ("a", first ? id : other), ("b", first ? other : id), ("action", action));
        if (changed != 1) throw new ServiceException("BAD_RELATION", "Lời mời hoặc quan hệ bạn bè không còn hợp lệ.");
    }

    public Task SetAvatarAsync(string id, string key, byte[]? photo, CancellationToken ct) =>
        Execute("UPDATE dbo.Accounts SET AvatarUrl=@key,AvatarBytes=CONVERT(varbinary(max),@bytes) WHERE Id=@id", ct,
            ("key", key), ("bytes", photo), ("id", id));

    public Task<byte[]?> PhotoAsync(string key, CancellationToken ct) => Query(
        "SELECT TOP 1 AvatarBytes FROM dbo.Accounts WHERE AvatarUrl=@key", async c => await c.ExecuteScalarAsync(ct) as byte[], ct, ("key", key));

    internal Task<long> PlaySecondsAsync(string id, CancellationToken ct) => Query("""
        SELECT SUM(CONVERT(bigint,DurationSeconds)) FROM dbo.vw_MatchHistory
        WHERE @id IN (WhiteUserId,BlackUserId) AND Status='finished' AND DurationSeconds>0
        """, async c => await c.ExecuteScalarAsync(ct) is long seconds ? seconds : 0L, ct, ("id", id));
}
