using System.Collections.Concurrent;
using ChessSever.Game;
using ChessSever.Services;
using Shared;

namespace ChessSever.Database;

internal record ArchivedChat(string Sender, string Content, DateTimeOffset SentAt);
internal record ArchiveGame(MatchState State, DateTimeOffset? Started, DateTimeOffset Ended, PlayedMove[] Moves, ArchivedChat[] Chat);

public sealed class GameArchive(ChessDatabase? database, ServerLog log)
{
    private readonly ConcurrentDictionary<string, ArchiveGame> _recent = new();
    private readonly object _queue = new();
    private Task _writer = Task.CompletedTask;
    public Task FlushAsync() { lock (_queue) return _writer; }

    internal void Record(GameRoom room)
    {
        var game = new ArchiveGame(room.Snapshot(), room.Started, DateTimeOffset.UtcNow, room.Moves.ToArray(),
            room.Chats.Select(c => new ArchivedChat(c.User, c.Text, c.Time)).ToArray());
        _recent[room.Id] = game;
        if (_recent.Count > 100) _recent.TryRemove(_recent.Values.MinBy(x => x.Ended)!.State.MatchId, out _);
        if (database is null) return;
        // Keep rating updates ordered without holding the room lock during SQL I/O.
        lock (_queue) _writer = _writer.ContinueWith(async _ =>
        {
            for (int attempt = 0; attempt < 3; attempt++)
            {
                try { await database.SaveAsync(game); return; }
                catch (Exception e)
                {
                    log.Write("ArchiveWriteFailed", match: room.Id, code: e.GetType().Name);
                    if (attempt < 2) await Task.Delay(250 * (attempt + 1));
                }
            }
        }, TaskScheduler.Default).Unwrap();
    }

    internal async Task<PlayedMove[]> MovesAsync(string id, string user, CancellationToken ct)
    {
        if (Guid.TryParseExact(id, "N", out _))
        {
            if (_recent.TryGetValue(id, out var game))
            {
                if (game.State.Status == "finished" && (game.State.White.UserId == user || game.State.Black.UserId == user)) return game.Moves;
            }
            else if (database is not null && await database.MovesAsync(id, user, ct) is { } saved) return saved;
        }
        throw new ServiceException("NO_REPLAY", "Không có ván đã hoàn tất.");
    }

    internal async Task<LobbyInfo> LobbyAsync(UserInfo user, int online, CancellationToken ct)
    {
        if (database is not null)
        {
            await FlushAsync().WaitAsync(TimeSpan.FromSeconds(3), ct);
            return await database.LobbyAsync(user.Id, online, ct);
        }
        var finished = Finished(user.Id);
        var games = finished.OrderByDescending(g => g.Ended).Take(20)
            .Select(g => new GameSummary(g.State.MatchId, g.State.White.Username, g.State.Black.Username,
                g.State.WinnerId is null ? "1/2-1/2" : g.State.WinnerId == g.State.White.UserId ? "1-0" : "0-1",
                g.State.EndReason!, g.Ended, g.State.Mode)).ToArray();
        var multiplayer = finished.Where(g => g.State.Mode != "practice").ToArray();
        int wins = multiplayer.Count(g => g.State.WinnerId == user.Id), draws = multiplayer.Count(g => g.State.WinnerId == null);
        return new(online, new(user.Username, 1200, wins, draws, multiplayer.Length - wins - draws, user.Avatar), [], games, false, false, false);
    }

    private ArchiveGame[] Finished(string id) => _recent.Values.Where(g => g.State.Status == "finished" &&
        (id == g.State.White.UserId || id == g.State.Black.UserId)).ToArray();

    internal async Task<PlayerProfile> ProfileAsync(Person person, UserInfo target, CancellationToken ct)
    {
        var lobby = await LobbyAsync(target, 0, ct);
        var row = lobby.Me;
        long seconds = database != null ? await database.PlaySecondsAsync(target.Id, ct) :
            Finished(target.Id).Where(g => g.State.Mode != "practice" && g.Started != null)
                .Sum(g => Math.Max(0L, (long)(g.Ended - g.Started!.Value).TotalSeconds));
        var history = lobby.Games.Where(g => person.Relation == "self" || g.Mode is "ranked" or "casual").ToArray();
        return new(person with { Elo = row.Elo, Avatar = row.Avatar }, row.Wins, row.Draws, row.Losses, seconds, history);
    }
}
