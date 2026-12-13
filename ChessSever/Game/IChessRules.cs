using Shared;

namespace ChessSever.Game;

// Bàn cờ gồm 64 ô từ a1 đến h8. Dấu '.' là ô trống. Quân trắng viết hoa.
public sealed record ChessPosition(string Board, string SideToMove, int Ply,
    string CastlingRights = "", int? EnPassantSquare = null);
public sealed record MoveOutcome(bool Accepted, ChessPosition Position,
    string? Error = null, string? EndReason = null, string? WinnerColor = null, string? San = null);

public interface IChessRules
{
    string Mode { get; }
    ChessPosition InitialPosition();
    // Không thay đổi vị trí và lịch sử đầu vào. Máy chủ dùng chung bộ luật cho nhiều phòng.
    MoveOutcome TryMove(ChessPosition position, string from, string to, string? promotion, IReadOnlyList<PlayedMove> history);
    string[] LegalMoves(ChessPosition position);
    bool IsInCheck(ChessPosition position);
    bool CanMate(ChessPosition position, bool white);
}
