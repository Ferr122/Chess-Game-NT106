namespace ChessSever.Game;

// Bàn cờ gồm 64 ô từ a1 đến h8. Dấu '.' là ô trống. Quân trắng viết hoa.
public sealed record ChessPosition(string Board, string SideToMove, int Ply,
    string CastlingRights = "", int? EnPassantSquare = null)
{
    // Giữ cả bộ đếm hòa và quyền đi quân để có thể quay lại đúng thế cờ khi đi lại.
    internal Chess.Shared.ChessBoard? Snapshot { get; init; }
}
public sealed record MoveOutcome(bool Accepted, ChessPosition Position,
    string? Error = null, string? EndReason = null, string? WinnerColor = null, string? San = null, string? Uci = null);

public interface IChessRules
{
    string Mode { get; }
    ChessPosition InitialPosition();
    // Không thay đổi vị trí đầu vào. Máy chủ dùng chung bộ luật cho nhiều phòng.
    MoveOutcome TryMove(ChessPosition position, string from, string to, string? promotion);
    string[] LegalMoves(ChessPosition position);
    bool IsInCheck(ChessPosition position);
    bool CanMate(ChessPosition position, bool white);
}
