namespace ChessSever.Game;

// Explicit network demo, to be replaced by the team's complete chess rules implementation.
public sealed class ScriptedChessRules : IChessRules
{
    public string Mode => "ScriptedDemo";
    public static readonly IReadOnlyList<string> Opening = Array.AsReadOnly(new[]
    {
        "e2e4", "e7e5", "g1f3", "b8c6", "f1c4", "g8f6", "d2d3", "f8c5", "c2c3", "d7d6"
    });

    public ChessPosition InitialPosition() => new(
        "RNBQKBNR" + "PPPPPPPP" + new string('.', 32) + "pppppppp" + "rnbqkbnr", "white", 0);

    public string? SuggestedDemoMove(ChessPosition position) =>
        position.Ply < Opening.Count ? Opening[position.Ply] : null;

    public MoveOutcome TryMove(ChessPosition position, string from, string to, string? promotion)
    {
        string? expected = SuggestedDemoMove(position);
        if (expected is null)
            return new(false, position, "Chuỗi demo đã hết. Có thể đầu hàng hoặc chờ tích hợp module luật cờ.");
        if (from + to != expected || !string.IsNullOrEmpty(promotion))
            return new(false, position, $"Chế độ demo: nước tiếp theo là {expected}.");
        char[] board = position.Board.ToCharArray();
        int source = (from[1] - '1') * 8 + from[0] - 'a';
        int target = (to[1] - '1') * 8 + to[0] - 'a';
        board[target] = board[source];
        board[source] = '.';
        return new(true, new(new string(board), position.SideToMove == "white" ? "black" : "white", position.Ply + 1));
    }
}
