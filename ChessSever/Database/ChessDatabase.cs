using System.Text.Json;
using ChessSever.Accounts;
using ChessSever.Services;
using Microsoft.Data.SqlClient;
using Shared;
using Shared.Protocol;

namespace ChessSever.Database;

public sealed class ChessDatabase(string connectionString) : IAccountStore
{
    private async Task<T> Query<T>(string sql, Func<SqlCommand, Task<T>> run, CancellationToken ct,
        params (string Name, object? Value)[] args)
    {
        await using var db = new SqlConnection(connectionString);
        await db.OpenAsync(ct);
        using var cmd = new SqlCommand(sql, db) { CommandTimeout = 6 };
        foreach (var (name, value) in args) cmd.Parameters.AddWithValue(name, value ?? DBNull.Value);
        return await run(cmd);
    }

    private Task<int> Execute(string sql, CancellationToken ct, params (string, object?)[] args) =>
        Query(sql, c => c.ExecuteNonQueryAsync(ct), ct, args);

    public async Task ImportAsync(string file, CancellationToken ct)
    {
        await Execute("SELECT TOP 0 Id FROM dbo.Accounts; SELECT TOP 0 MatchId FROM dbo.MatchAnalysis; SELECT TOP 0 MatchMode FROM dbo.vw_MatchHistory; SELECT TOP 0 Id FROM dbo.PracticeGames; SELECT TOP 0 UserId FROM dbo.vw_ChatRestrictions", ct);
        if (!File.Exists(file)) return;
        var accounts = JsonSerializer.Deserialize<Account[]>(await File.ReadAllTextAsync(file, ct), PacketCodec.Json)
            ?? throw new InvalidDataException();
        foreach (var a in accounts)
        {
            var old = await FindByUsernameAsync(a.Username, ct);
            if (old is null) await CreateAsync(a, ct);
            else if (old.Id != a.Id) throw new InvalidDataException("Account import conflict");
        }
    }

    public Task<Account?> FindByUsernameAsync(string username, CancellationToken ct) => Find(false, username, ct);
    public Task<Account?> FindByEmailAsync(string email, CancellationToken ct) => Find(true, email, ct);
    private Task<Account?> Find(bool byEmail, string value, CancellationToken ct) => Query<Account?>(
        "SELECT Id,Username,Email,Salt,PasswordHash,Iterations,SecurityStamp FROM dbo.Accounts WHERE " +
        (byEmail ? "Email=@value" : "Username=@value"), async c =>
        {
            using var r = await c.ExecuteReaderAsync(ct);
            return await r.ReadAsync(ct) ? new Account(r.GetString(0), r.GetString(1), r.GetString(2), r.GetString(3),
                r.GetString(4), r.GetInt32(5), r.GetString(6)) : null;
        }, ct, ("value", value));

    public async Task CreateAsync(Account a, CancellationToken ct)
    {
        try
        {
            await Execute("EXEC dbo.sp_Account_Create @id,@name,@email,@salt,@hash,@iterations,@stamp", ct,
                ("id", a.Id), ("name", a.Username), ("email", a.Email), ("salt", a.Salt), ("hash", a.PasswordHash),
                ("iterations", a.Iterations), ("stamp", a.SecurityStamp));
        }
        catch (SqlException e) when (e.Number is 2601 or 2627)
        { throw new ServiceException("ACCOUNT_EXISTS", "Tên đăng nhập hoặc địa chỉ thư điện tử đã được sử dụng."); }
    }

    public Task<bool> ReplacePasswordAsync(Account a, string expectedStamp, CancellationToken ct) => Query(
        "EXEC dbo.sp_Account_ReplacePassword @id,@expected,@salt,@hash,@iterations,@stamp",
        async c => await c.ExecuteScalarAsync(ct) is 1, ct, ("id", a.Id), ("expected", expectedStamp),
        ("salt", a.Salt), ("hash", a.PasswordHash), ("iterations", a.Iterations), ("stamp", a.SecurityStamp));

    internal Task SaveAsync(ArchiveGame game)
    {
        var state = game.State;
        if (state.Mode != "practice") return SaveMultiplayerAsync(game);
        if (state.Status != "finished") return Task.CompletedTask;
        bool white = state.White.UserId != "computer";
        return Execute("""
            IF NOT EXISTS (SELECT 1 FROM dbo.PracticeGames WHERE Id=@id)
                INSERT dbo.PracticeGames(Id,UserId,HumanWhite,Difficulty,Result,EndReason,EndedAt,Moves)
                VALUES(@id,@user,@white,@level,@result,@reason,@ended,@moves);
            """, default, ("id", state.MatchId), ("user", white ? state.White.UserId : state.Black.UserId),
            ("white", white), ("level", state.Level), ("reason", state.EndReason), ("ended", game.Ended),
            ("result", state.WinnerId == null ? "1/2-1/2" : state.White.UserId == state.WinnerId ? "1-0" : "0-1"),
            ("moves", JsonSerializer.Serialize(game.Moves)));
    }

    private Task SaveMultiplayerAsync(ArchiveGame game) => Execute("""
        SET XACT_ABORT ON;
        BEGIN TRANSACTION;
        IF NOT EXISTS (SELECT 1 FROM dbo.Matches WITH (UPDLOCK,HOLDLOCK) WHERE Id=@id)
        BEGIN
            INSERT dbo.Matches(Id,WhiteUserId,BlackUserId,Status,RulesMode,MatchMode,Version,CurrentBoard,SideToMove,Ply,StartedAt,ReadyDeadline)
            VALUES(@id,@white,@black,'active',@rules,@mode,@version-1,@board,@side,@ply,@started,@deadline);
            INSERT dbo.MatchMoves(MatchId,Ply,PlayerId,Side,FromSquare,ToSquare,Promotion,Notation,BoardAfter)
            SELECT @id,Ply,IIF(Ply%2=1,@white,@black),IIF(Ply%2=1,'white','black'),LEFT(Uci,2),SUBSTRING(Uci,3,2),
                NULLIF(SUBSTRING(Uci,5,1),''), San, Board
            FROM OPENJSON(@moves) WITH(Ply int,Uci varchar(5),San varchar(16),Board char(64));
            INSERT dbo.MatchChats(MatchId,SenderId,Content,SentAt)
            SELECT @id,Sender,Content,SentAt FROM OPENJSON(@chat) WITH(Sender char(32), Content nvarchar(500), SentAt datetimeoffset);
            EXEC dbo.sp_Match_Complete @id,@status,@reason,@winner,@version;
            UPDATE dbo.Matches SET EndedAt=@ended,CreatedAt=COALESCE(@started,@ended) WHERE Id=@id;
        END;
        COMMIT;
        """, default, ("id", game.State.MatchId), ("white", game.State.White.UserId), ("black", game.State.Black.UserId),
        ("rules", game.State.RulesMode), ("version", game.State.Version), ("board", game.State.Board), ("side", game.State.SideToMove),
        ("ply", game.State.Ply), ("started", game.Started), ("deadline", game.State.ReadyDeadline), ("ended", game.Ended),
        ("status", game.State.Status), ("winner", game.State.WinnerId), ("reason", game.State.EndReason), ("mode", game.State.Mode),
        ("moves", JsonSerializer.Serialize(game.Moves)), ("chat", JsonSerializer.Serialize(game.Chat)));

    internal Task<PlayedMove[]?> MovesAsync(string id, string user, CancellationToken ct) => Query<PlayedMove[]?>("""
        IF EXISTS (SELECT 1 FROM dbo.Matches WHERE Id=@id AND @user IN (WhiteUserId,BlackUserId) AND Status='finished')
            SELECT Ply,FromSquare+ToSquare+ISNULL(Promotion,''),Notation,BoardAfter FROM dbo.MatchMoves WHERE MatchId=@id ORDER BY Ply;
        ELSE IF EXISTS (SELECT 1 FROM dbo.PracticeGames WHERE Id=@id AND UserId=@user)
            SELECT Ply,Uci,San,Board FROM OPENJSON((SELECT Moves FROM dbo.PracticeGames WHERE Id=@id AND UserId=@user))
            WITH(Ply int,Uci varchar(5),San varchar(16),Board char(64)) ORDER BY Ply;
        """, async c =>
        {
            using var r = await c.ExecuteReaderAsync(ct);
            if (r.FieldCount == 0) return null;
            List<PlayedMove> moves = [];
            while (await r.ReadAsync(ct)) moves.Add(new(r.GetInt32(0), r.GetString(1).Trim(), r.GetString(2), r.GetString(3)));
            return moves.ToArray();
        }, ct, ("id", id), ("user", user));

    internal Task<int> RatingAsync(string id, CancellationToken ct) => Query("SELECT Elo FROM dbo.Accounts WHERE Id=@id",
        async c => await c.ExecuteScalarAsync(ct) is int rating ? rating : throw new InvalidDataException(), ct, ("id", id));

    internal Task<LobbyInfo> LobbyAsync(string id, int online, CancellationToken ct) => Query<LobbyInfo>("""
        SELECT Username,Elo,Wins,Draws,Losses,COALESCE(AvatarUrl,N'♞'),Id FROM dbo.Accounts
        WHERE Id=@id OR Id IN (SELECT TOP 20 Id FROM dbo.vw_Leaderboard ORDER BY RankPosition)
        ORDER BY Elo DESC,Wins DESC,Losses,CreatedAt,Id;
        SELECT TOP 20 * FROM (
            SELECT MatchId,WhiteUsername,BlackUsername,
                CASE WHEN WinnerId IS NULL THEN '1/2-1/2' WHEN WinnerId=WhiteUserId THEN '1-0' ELSE '0-1' END AS Result,EndReason,EndedAt,
                MatchMode,IIF(WhiteUserId=@id,WhiteEloDelta,BlackEloDelta) AS Delta,0 AS Difficulty
            FROM dbo.vw_MatchHistory WHERE @id IN (WhiteUserId,BlackUserId) AND Status='finished'
            UNION ALL
            SELECT p.Id,IIF(p.HumanWhite=1,a.Username,''),IIF(p.HumanWhite=0,a.Username,''),
                p.Result,p.EndReason,p.EndedAt,'practice',NULL,p.Difficulty
            FROM dbo.PracticeGames p JOIN dbo.Accounts a ON a.Id=p.UserId WHERE p.UserId=@id
        ) history ORDER BY EndedAt DESC;
        """, async c =>
        {
            using var r = await c.ExecuteReaderAsync(ct);
            List<Standing> top = [];
            Standing? me = null;
            while (await r.ReadAsync(ct))
            {
                var row = new Standing(r.GetString(0), r.GetInt32(1), r.GetInt32(2), r.GetInt32(3), r.GetInt32(4), r.GetString(5));
                if (r.GetString(6) == id) me = row;
                if (top.Count < 20) top.Add(row);
            }
            List<GameSummary> games = [];
            await r.NextResultAsync(ct);
            while (await r.ReadAsync(ct))
            {
                string Name(int column) => r.GetString(column) is { Length: > 0 } name ? name : MatchMode.Computer(r.GetInt32(8));
                games.Add(new(r.GetString(0), Name(1), Name(2), r.GetString(3), r.GetString(4),
                    r.GetDateTimeOffset(5), r.GetString(6), r.IsDBNull(7) ? null : r.GetInt32(7)));
            }
            return new(online, me ?? throw new InvalidDataException(), top.ToArray(), games.ToArray(), false, false, false);
        }, ct, ("id", id));

    internal Task AvatarAsync(string id, string avatar, CancellationToken ct) =>
        Execute("UPDATE dbo.Accounts SET AvatarUrl=@avatar WHERE Id=@id", ct, ("id", id), ("avatar", avatar));

    internal Task<string?> AnalysisAsync(string id, CancellationToken ct) => Query(
        "SELECT Payload FROM dbo.MatchAnalysis WHERE MatchId=@id UNION ALL SELECT Analysis FROM dbo.PracticeGames WHERE Id=@id",
        async c => await c.ExecuteScalarAsync(ct) as string, ct, ("id", id));
    internal Task SaveAnalysisAsync(string id, string payload, CancellationToken ct) => Execute("""
        UPDATE dbo.PracticeGames SET Analysis=@data WHERE Id=@id;
        IF @@ROWCOUNT>0 RETURN;
        UPDATE dbo.MatchAnalysis SET Payload=@data WHERE MatchId=@id;
        IF @@ROWCOUNT=0 INSERT dbo.MatchAnalysis VALUES(@id,@data);
        """, ct, ("id", id), ("data", payload));

    internal Task<(int Count, DateTimeOffset? Until)> RestrictionsAsync(string id, CancellationToken ct) => Query<(int, DateTimeOffset?)>(
        "SELECT ISNULL(MAX(Strikes),0),MAX(MutedUntil) FROM dbo.vw_ChatRestrictions WHERE UserId=@id",
        async c => { using var r = await c.ExecuteReaderAsync(ct); await r.ReadAsync(ct);
            return (r.GetInt32(0), r.IsDBNull(1) ? null : r.GetDateTimeOffset(1)); }, ct, ("id", id));
    internal Task ViolationAsync(string id, DateTimeOffset? until, CancellationToken ct) => Execute(
        "INSERT dbo.ModerationViolations(UserId,MutedUntil) VALUES(@id,@until)", ct, ("id", id), ("until", until));

    internal Task ModerateAsync(string id, ModerationAction action, DateTimeOffset? until, CancellationToken ct) => Execute("""
        SET XACT_ABORT ON;
        BEGIN TRANSACTION;
        IF @action='Unmute'
        BEGIN
            UPDATE dbo.ModerationViolations SET MutedUntil=NULL WHERE UserId=@id AND MutedUntil>SYSDATETIMEOFFSET();
        END;
        INSERT dbo.ModerationActions(UserId,ActionName,MutedUntil) VALUES(@id,@action,@until);
        COMMIT;
        """, ct, ("id", id), ("action", action.ToString()), ("until", until));

    internal Task<Dictionary<string, ChatRestriction>> RestrictionsAsync(CancellationToken ct) => Query("""
        SELECT r.UserId,a.Username,r.Strikes,r.MutedUntil FROM dbo.vw_ChatRestrictions r JOIN dbo.Accounts a ON a.Id=r.UserId
        """, async c =>
        {
            Dictionary<string, ChatRestriction> rows = [];
            using var r = await c.ExecuteReaderAsync(ct);
            while (await r.ReadAsync(ct)) rows[r.GetString(0)] = new(r.GetString(1), r.GetInt32(2), r.IsDBNull(3) ? null : r.GetDateTimeOffset(3));
            return rows;
        }, ct);
}
