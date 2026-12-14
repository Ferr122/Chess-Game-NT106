using Chess.Shared;
using static Chess.Shared.BoardEncoding;

namespace ChessClient;

internal sealed class PremoveQueue
{
    internal readonly record struct Plan(int From, int To, string? Promotion);
    private readonly Queue<Plan> _moves = new();
    private ChessBoard? _preview;
    public string? Board { get; private set; }
    public int Count => _moves.Count;
    public Plan Next => _moves.Peek();
    public bool IsDestination(int index) => _moves.Any(move => move.To == index);

    public void Clear()
    {
        _moves.Clear();
        _preview = null;
        Board = null;
    }

    public bool Rebuild(string board, bool white, string rights)
    {
        _preview = Decode(board, white ? PieceColor.White : PieceColor.Black, rights);
        foreach (var plan in _moves)
        {
            if (Preview(plan)) continue;
            Clear();
            return false;
        }
        Board = Count == 0 ? board : Encode(_preview);
        return true;
    }

    public IEnumerable<int> Targets(int from) => _preview?.GetLegalMoves(Square(from)).Select(Index) ?? [];

    private bool Preview(Plan plan) => _preview != null && _preview.TryPreviewMove(Square(plan.From), Square(plan.To),
        plan.Promotion switch { "n" => PieceType.Knight, "r" => PieceType.Rook, "b" => PieceType.Bishop, _ => PieceType.Queen });

    public bool Enqueue(Plan plan)
    {
        if (!Preview(plan)) return false;
        _moves.Enqueue(plan);
        Board = Encode(_preview!);
        return true;
    }

    public Plan Dequeue()
    {
        _preview = null;
        Board = null;
        return _moves.Dequeue();
    }
}
