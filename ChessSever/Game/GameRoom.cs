using ChessSever.Networking;
using Shared;

namespace ChessSever.Game;

internal sealed class GameRoom(ClientSession? white, ClientSession? black, IChessRules rules,
    DateTimeOffset readyDeadline, string mode, TimeProvider time, int level = 0)
{
    public object Gate { get; } = new();
    public string Id { get; } = Guid.NewGuid().ToString("N");
    public ClientSession? White { get; set; } = white;
    public ClientSession? Black { get; set; } = black;
    public int Level { get; } = level;
    public bool Practice => Level != 0;
    public bool Public => mode is "ranked" or "casual";
    public HashSet<ClientSession> Viewers { get; } = [];
    public LiveGame Listing() => new(Id, mode, WhiteUser.Username, White!.Rating, BlackUser.Username, Black!.Rating,
        _whiteMs, _blackMs, _turnStarted, Position.SideToMove, Moves.Count, Viewers.Count);

    public LivePosition LiveSnapshot() => new(Listing(), Version, Position.Board, Moves.LastOrDefault()?.Uci,
        Moves.TakeLast(40).Select(m => m.San).ToArray(), rules.IsInCheck(Position), Status switch
        {
            "aborted" => "*", "finished" when WinnerId == null => "1/2-1/2",
            "finished" => WinnerId == WhiteUser.Id ? "1-0" : "0-1", _ => null
        }, EndReason);
    public bool ComputerTurn => (Position.SideToMove == "white" ? White : Black) == null;
    public CancellationTokenSource? Search { get; set; }
    public string WhiteKey { get; } = Convert.ToHexString(System.Security.Cryptography.RandomNumberGenerator.GetBytes(32));
    public string BlackKey { get; } = Convert.ToHexString(System.Security.Cryptography.RandomNumberGenerator.GetBytes(32));
    public UserInfo WhiteUser { get; } = white?.User ?? new("computer", MatchMode.Computer(level));
    public UserInfo BlackUser { get; } = black?.User ?? new("computer", MatchMode.Computer(level));
    public bool WhiteReady { get; set; }
    public bool BlackReady { get; set; }
    public int Version { get; set; }
    public string Status { get; set; } = "awaitingReady";
    public ChessPosition Position { get; set; } = rules.InitialPosition();
    public string? WinnerId { get; set; }
    public string? EndReason { get; set; }
    public DateTimeOffset ReadyDeadline { get; } = readyDeadline;
    public DateTimeOffset? Started { get; private set; }
    public List<PlayedMove> Moves { get; } = [];
    public List<(string User, string Text, DateTimeOffset Time)> Chats { get; } = [];
    public string? DrawOfferedBy { get; set; }
    private string[] _legal = [];
    private long _whiteMs, _blackMs, _tick, _turnStarted;
    private readonly Stack<ChessPosition> _history = [];

    public void Start()
    {
        Status = "active";
        Started = time.GetUtcNow();
        _tick = time.GetTimestamp();
        _turnStarted = Started.Value.ToUnixTimeMilliseconds();
        _legal = rules.LegalMoves(Position);
    }

    private long Elapsed => (long)time.GetElapsedTime(_tick).TotalMilliseconds;
    public bool FlagFell => Status == "active" && _turnStarted != 0 &&
        (Position.SideToMove == "white" ? _whiteMs : _blackMs) + Elapsed >= MatchMode.ClockMs;

    public void StopClock()
    {
        if (_turnStarted == 0) return;
        if (Position.SideToMove == "white") _whiteMs = Math.Min(MatchMode.ClockMs, _whiteMs + Elapsed);
        else _blackMs = Math.Min(MatchMode.ClockMs, _blackMs + Elapsed);
        _turnStarted = 0;
    }

    public void Record(MoveRequest request, MoveOutcome outcome)
    {
        StopClock();
        if (Practice) _history.Push(Position);
        Position = outcome.Position;
        string uci = outcome.Uci ?? request.From + request.To + request.Promotion?.ToLowerInvariant();
        Moves.Add(new(Position.Ply, uci, outcome.San ?? uci, Position.Board));
        _legal = rules.LegalMoves(Position);
        DrawOfferedBy = null;
        _tick = time.GetTimestamp();
        _turnStarted = time.GetUtcNow().ToUnixTimeMilliseconds();
    }

    public void Undo()
    {
        Search?.Cancel();
        StopClock();
        do
        {
            Position = _history.Pop();
            Moves.RemoveAt(Moves.Count - 1);
        } while (ComputerTurn);
        _legal = rules.LegalMoves(Position);
        _tick = time.GetTimestamp();
        _turnStarted = time.GetUtcNow().ToUnixTimeMilliseconds();
        Version++;
    }

    // Call while holding Gate. New snapshots contain only immutable strings/records.
    public MatchState Snapshot() => new(Id, Version, Status,
        new(WhiteUser.Id, WhiteUser.Username, WhiteReady, WhiteUser.Avatar),
        new(BlackUser.Id, BlackUser.Username, BlackReady, BlackUser.Avatar),
        Position.Board, Position.SideToMove, Position.Ply, ReadyDeadline,
        rules.Mode, WinnerId, EndReason, rules.IsInCheck(Position),
        Moves.LastOrDefault(), DrawOfferedBy, Status == "active" ? string.Join(' ', _legal) : "",
        _whiteMs, _blackMs, _turnStarted, mode, Level, Position.CastlingRights);
}
