using Chess.Shared;

namespace ChessSever.Game;

public sealed class StandardChessRules : IChessRules
{
    private const string Symbols = ".PRNBQK";
    private static readonly ChessPosition Start = Snapshot(new ChessBoard(), 0);
    public string Mode => "Standard";
    public ChessPosition InitialPosition() => Start;

    // Grid[0,0] là a8, còn Board[0] trong giao thức là a1.
    private static Position Square(int index) => new(7 - index / 8, index % 8);
    private static string Name(Position p) => $"{(char)('a' + p.Col)}{8 - p.Row}";
    private static bool Valid(string name) => name is [>= 'a' and <= 'h', >= '1' and <= '8'];
    private static Position Parse(string name) => new('8' - name[1], name[0] - 'a');

    private static ChessPosition Snapshot(ChessBoard board, int ply)
    {
        var cells = new char[64];
        for (int i = 0; i < cells.Length; i++)
        {
            var square = Square(i);
            var piece = board.Grid[square.Row, square.Col];
            char symbol = Symbols[(int)(piece?.Type ?? PieceType.None)];
            cells[i] = piece?.Color == PieceColor.Black ? char.ToLowerInvariant(symbol) : symbol;
        }
        int? ep = board.EnPassantTarget is { } target ? (7 - target.Row) * 8 + target.Col : null;
        return new(new string(cells), board.CurrentTurn == PieceColor.White ? "white" : "black", ply,
            board.CastlingRights, ep) { Snapshot = board };
    }

    private static ChessBoard BoardFor(ChessPosition position)
    {
        if (position.Snapshot is { } saved) return saved;
        var grid = new Piece?[8, 8];
        for (int i = 0; i < 64; i++)
        {
            char symbol = position.Board[i];
            if (symbol == '.') continue;
            var square = Square(i);
            var type = (PieceType)Symbols.IndexOf(char.ToUpperInvariant(symbol));
            var color = char.IsUpper(symbol) ? PieceColor.White : PieceColor.Black;
            bool moved = type switch
            {
                PieceType.King => !position.CastlingRights.Any(c => char.IsUpper(c) == char.IsUpper(symbol)),
                PieceType.Rook => !position.CastlingRights.Contains(i switch { 0 => 'Q', 7 => 'K', 56 => 'q', 63 => 'k', _ => '-' }),
                _ => false
            };
            grid[square.Row, square.Col] = new(type, color, moved);
        }
        return new(grid, position.SideToMove == "white" ? PieceColor.White : PieceColor.Black,
            position.EnPassantSquare is int ep ? Square(ep) : null);
    }

    public string[] LegalMoves(ChessPosition position)
    {
        var board = BoardFor(position);
        if (board.IsGameOver()) return [];
        List<string> moves = [];
        for (int i = 0; i < 64; i++)
        {
            var from = Square(i);
            if (board.Grid[from.Row, from.Col]?.Color != board.CurrentTurn) continue;
            foreach (var to in board.GetLegalMoves(from)) moves.Add(Name(from) + Name(to));
        }
        return moves.ToArray();
    }

    public bool IsInCheck(ChessPosition position)
    {
        var board = BoardFor(position);
        return board.IsKingInCheck(board.CurrentTurn);
    }

    public bool CanMate(ChessPosition position, bool white)
    {
        var pieces = position.Board.Where(c => c != '.' && char.IsUpper(c) == white).Select(char.ToUpperInvariant).ToArray();
        if (pieces.Any(c => c is 'P' or 'R' or 'Q')) return true;
        if (pieces.Contains('N')) return pieces.Length > 2 || position.Board.Any(c => (white ? "pnbr" : "PNBR").Contains(c));
        if (!pieces.Contains('B')) return false;
        if (position.Board.Any(c => char.ToUpperInvariant(c) is 'N' or 'P')) return true;
        return Enumerable.Range(0, 64).Where(i => char.ToUpperInvariant(position.Board[i]) == 'B')
            .Select(i => (i / 8 + i % 8) % 2).Distinct().Count() > 1;
    }

    public MoveOutcome TryMove(ChessPosition position, string from, string to, string? promotion)
    {
        if (!Valid(from) || !Valid(to)) return new(false, position, "Ô cờ không hợp lệ.");
        var before = BoardFor(position);
        var source = Parse(from);
        var target = Parse(to);
        var piece = before.Grid[source.Row, source.Col];
        if (piece == null || piece.Color != before.CurrentTurn) return new(false, position, "Hãy chọn quân của bên đang đi.");
        bool promotes = piece.Type == PieceType.Pawn && target.Row is 0 or 7;
        if (!string.IsNullOrEmpty(promotion) && (!promotes || promotion.Length != 1 || !"qrbnQRBN".Contains(promotion[0])))
            return new(false, position, "Chỉ chọn hậu, xe, tượng hoặc mã khi phong cấp.");
        var choice = string.IsNullOrEmpty(promotion) ? PieceType.Queen : (PieceType)Symbols.IndexOf(char.ToUpperInvariant(promotion[0]));

        // Luôn đi trên bản sao, kể cả lúc chỉ kiểm tra gợi ý của Stockfish.
        var next = before.Clone();
        var result = next.TryMakeMoveWithResult(source, target, choice);
        if (!result.IsSuccess) return new(false, position, result.Reason);
        string? reason = next.Status switch
        {
            GameStatus.Checkmate => "Checkmate", GameStatus.Stalemate => "Stalemate",
            GameStatus.DrawInsufficientMaterial => "InsufficientMaterial", GameStatus.DrawFiftyMoveRule => "FiftyMoves",
            GameStatus.DrawThreefoldRepetition => "Repetition", _ => null
        };
        string san = Notation(before, piece, source, target, promotes ? choice : PieceType.None);
        san += next.Status == GameStatus.Checkmate ? "#" : next.CheckedKingColor != PieceColor.None ? "+" : "";
        string uci = from + to + (promotes ? char.ToLowerInvariant(Symbols[(int)choice]).ToString() : "");
        return new(true, Snapshot(next, position.Ply + 1), EndReason: reason,
            WinnerColor: next.Winner == PieceColor.None ? null : position.SideToMove, San: san, Uci: uci);
    }

    private static string Notation(ChessBoard board, Piece piece, Position from, Position to, PieceType promotion)
    {
        if (piece.Type == PieceType.King && Math.Abs(from.Col - to.Col) == 2) return to.Col == 6 ? "O-O" : "O-O-O";
        bool pawn = piece.Type == PieceType.Pawn;
        bool capture = board.Grid[to.Row, to.Col] != null || (pawn && from.Col != to.Col);
        string prefix = pawn ? (capture ? Name(from)[..1] : "") : Symbols[(int)piece.Type].ToString();
        if (!pawn && piece.Type != PieceType.King)
        {
            var others = Enumerable.Range(0, 64).Select(Square).Where(s => s != from && board.Grid[s.Row, s.Col] is { } other
                && other.Type == piece.Type && other.Color == piece.Color && board.GetLegalMoves(s).Contains(to)).ToArray();
            if (others.Length > 0)
                prefix += others.All(s => s.Col != from.Col) ? Name(from)[..1] : others.All(s => s.Row != from.Row) ? Name(from)[1..] : Name(from);
        }
        return prefix + (capture ? "x" : "") + Name(to) + (promotion == PieceType.None ? "" : "=" + Symbols[(int)promotion]);
    }
}
