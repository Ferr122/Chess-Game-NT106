namespace Chess.Shared;

// The wire format starts at a1, while Grid[0,0] is a8.
public static class BoardEncoding
{
    public const string Symbols = ".PRNBQK";
    public static Position Square(int index) => new(7 - index / 8, index % 8);
    public static int Index(Position square) => (7 - square.Row) * 8 + square.Col;

    public static string Encode(ChessBoard board)
    {
        var cells = new char[64];
        for (int i = 0; i < cells.Length; i++)
        {
            var square = Square(i);
            var piece = board.Grid[square.Row, square.Col];
            char symbol = Symbols[(int)(piece?.Type ?? PieceType.None)];
            cells[i] = piece?.Color == PieceColor.Black ? char.ToLowerInvariant(symbol) : symbol;
        }
        return new string(cells);
    }

    public static ChessBoard Decode(string cells, PieceColor turn, string castlingRights, int? enPassant = null)
    {
        var grid = new Piece?[8, 8];
        for (int i = 0; i < 64; i++)
        {
            char symbol = cells[i];
            if (symbol == '.') continue;
            var square = Square(i);
            var type = (PieceType)Symbols.IndexOf(char.ToUpperInvariant(symbol));
            var color = char.IsUpper(symbol) ? PieceColor.White : PieceColor.Black;
            bool moved = type switch
            {
                PieceType.King => !castlingRights.Any(c => char.IsUpper(c) == char.IsUpper(symbol)),
                PieceType.Rook => !castlingRights.Contains(i switch { 0 => 'Q', 7 => 'K', 56 => 'q', 63 => 'k', _ => '-' }),
                _ => false
            };
            grid[square.Row, square.Col] = new(type, color, moved);
        }
        return new(grid, turn, enPassant is int ep ? Square(ep) : null);
    }
}
