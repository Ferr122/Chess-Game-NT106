using ChessSever.Networking;
using ChessSever.Services;
using Shared;

namespace ChessSever.Game;

public sealed partial class GameCoordinator
{
    private readonly SemaphoreSlim _searchSlots = new(2);

    public object StartPractice(ClientSession session, PracticeRequest request)
    {
        lock (_lobby)
        {
            RequireAvailable(session);
            if (request.Level is < 1 or > 4 || request.Color is not ("white" or "black" or "random"))
                throw new ServiceException("BAD_INPUT", "Hãy chọn màu quân và độ khó.");
            if (!File.Exists(engine))
                throw new ServiceException("NO_ENGINE", "Máy chủ chưa hỗ trợ chơi với máy.");
            bool white = request.Color == "white" || (request.Color == "random" && Random.Shared.Next(2) == 0);
            Pair(white ? session : null, white ? null : session, "practice", request.Level);
            return new { };
        }
    }

    private void ValidatePracticeLocked(GameRoom room, ClientSession player, int version)
    {
        EnsureMember(room, player);
        if (!room.Practice) throw new ServiceException("PRACTICE_ONLY", "Chỉ dùng được khi chơi với máy.");
        if (room.Status != "active" || CheckClockLocked(room) || room.Version != version)
            throw new ServiceException("OUT_OF_SYNC", "Thế cờ đã thay đổi. Hãy thử lại.");
    }

    public MatchState Undo(ClientSession player, PracticeAction request)
    {
        var room = GetRoom(player, request.MatchId);
        lock (room.Gate)
        {
            ValidatePracticeLocked(room, player, request.Version);
            if (room.Moves.Count <= (room.White == player ? 0 : 1))
                throw new ServiceException("NO_MOVE", "Bạn chưa đi nước nào.");
            room.Undo();
            var state = room.Snapshot();
            Broadcast(room, "MoveUndone", state);
            return state;
        }
    }

    public async Task<MoveHint> HintAsync(ClientSession player, PracticeAction request, CancellationToken ct)
    {
        var room = GetRoom(player, request.MatchId);
        string position;
        lock (room.Gate)
        {
            ValidatePracticeLocked(room, player, request.Version);
            if (room.ComputerTurn) throw new ServiceException("NOT_YOUR_TURN", "Hãy chờ đến lượt bạn.");
            position = PositionCommand(room);
        }
        string move;
        try { move = await SearchAsync(position, 4, ct); }
        catch (Exception ex) when (!ct.IsCancellationRequested)
        {
            log.Write("HintFailed", match: room.Id, code: ex.GetType().Name);
            throw new ServiceException("NO_HINT", "Chưa tìm được nước gợi ý. Hãy thử lại.");
        }
        lock (room.Gate)
        {
            ValidatePracticeLocked(room, player, request.Version);
            if (!RequireRules().TryMove(room.Position, move[..2], move[2..4], move[4..], room.Moves).Accepted)
                throw new ServiceException("NO_HINT", "Không tìm được nước đi hợp lệ.");
            return new(move);
        }
    }

    private static string PositionCommand(GameRoom room) => room.Moves.Count == 0 ? "position startpos" :
        "position startpos moves " + string.Join(' ', room.Moves.Select(m => m.Uci));

    private async Task<string> SearchAsync(string position, int level, CancellationToken ct)
    {
        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(ct);
        timeout.CancelAfter(TimeSpan.FromSeconds(7));
        await _searchSlots.WaitAsync(timeout.Token);
        try
        {
            var (skill, nodes) = level switch { 1 => (0, 800), 2 => (5, 4000), 3 => (12, 16000), _ => (20, 48000) };
            return await ReviewService.WithEngineAsync(engine!, async (input, next) =>
            {
                await input.WriteLineAsync($"setoption name Skill Level value {skill}");
                await input.WriteLineAsync(position);
                await input.WriteLineAsync($"go nodes {nodes}");
                string line;
                while (!(line = await next()).StartsWith("bestmove ", StringComparison.Ordinal)) { }
                string move = line.Split(' ')[1];
                return move.Length is 4 or 5 ? move : throw new InvalidDataException();
            }, timeout.Token);
        }
        finally { _searchSlots.Release(); }
    }

    private void ScheduleComputerLocked(GameRoom room)
    {
        if (room.Status != "active" || !room.ComputerTurn) return;
        int version = room.Version;
        var position = PositionCommand(room);
        var search = room.Search = new CancellationTokenSource();
        _ = Task.Run(async () =>
        {
            try
            {
                var move = await SearchAsync(position, room.Level, search.Token);
                lock (room.Gate)
                {
                    if (room.Version != version || _stopping || CheckClockLocked(room)) return;
                    ApplyMoveLocked(room, new(room.Id, version, move[..2], move[2..4], move[4..]), "computer");
                }
            }
            catch (Exception ex)
            {
                lock (room.Gate)
                {
                    if (room.Version != version || search.IsCancellationRequested || CheckClockLocked(room)) return;
                    log.Write("ComputerMoveFailed", match: room.Id, code: ex.GetType().Name);
                    EndLocked(room, "aborted", "EngineError", null);
                }
            }
            finally
            {
                lock (room.Gate) if (room.Search == search) room.Search = null;
                search.Dispose();
                ReleaseEndedRoom(room);
            }
        });
    }
}
