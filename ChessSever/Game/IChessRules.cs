namespace ChessSever.Game;

// Board is exactly 64 characters: a1..h1, a2..h2, ... a8..h8; '.' means empty.
// Implementations return a new position and never mutate the supplied position.
public sealed record ChessPosition(string Board, string SideToMove, int Ply);
public sealed record MoveOutcome(bool Accepted, ChessPosition Position,
    string? Error = null, string? EndReason = null, string? WinnerColor = null);

public interface IChessRules
{
    string Mode { get; }
    ChessPosition InitialPosition();
    MoveOutcome TryMove(ChessPosition position, string from, string to, string? promotion);
    string? SuggestedDemoMove(ChessPosition position) => null;
}
