using System;
using System.Collections.Generic;

namespace Chess.Shared
{
    public enum PieceColor { None, White, Black }
    public enum PieceType { None, Pawn, Rook, Knight, Bishop, Queen, King }

    public enum GameStatus
    {
        WaitingForPlayers,
        InProgress,
        Check,
        Checkmate,
        Stalemate,
        DrawInsufficientMaterial,
        DrawFiftyMoveRule,
        DrawThreefoldRepetition
    }

    public struct Position : IEquatable<Position>
    {
        public int Row { get; set; } // 0 - 7 (0: hàng 8, 7: hàng 1)
        public int Col { get; set; } // 0 - 7 (0: cột a, 7: cột h)

        public Position(int row, int col)
        {
            Row = row;
            Col = col;
        }

        public bool IsValid() => Row >= 0 && Row < 8 && Col >= 0 && Col < 8;
        public bool Equals(Position other) => Row == other.Row && Col == other.Col;
        public override bool Equals(object obj) => obj is Position other && Equals(other);
        public override int GetHashCode() => HashCode.Combine(Row, Col);
        public static bool operator ==(Position left, Position right) => left.Equals(right);
        public static bool operator !=(Position left, Position right) => !left.Equals(right);
    }

    public class Piece
    {
        public PieceType Type { get; set; }
        public PieceColor Color { get; set; }
        public bool HasMoved { get; set; }

        public Piece(PieceType type, PieceColor color, bool hasMoved = false)
        {
            Type = type;
            Color = color;
            HasMoved = hasMoved;
        }

        public Piece Clone() => new Piece(Type, Color, HasMoved);
    }

    public class MoveRequest
    {
        public string RoomId { get; set; } = string.Empty;
        public Position From { get; set; }
        public Position To { get; set; }
        public PieceType PromotionType { get; set; } = PieceType.Queen;
    }

    public class MoveResult
    {
        public bool IsSuccess { get; set; }
        public string Reason { get; set; } = string.Empty;
        public BoardStateDto BoardState { get; set; }
    }

    public class BoardStateDto
    {
        public Piece[][] Grid { get; set; } = Array.Empty<Piece[]>();
        public PieceColor CurrentTurn { get; set; }
        public GameStatus Status { get; set; }
        public PieceColor Winner { get; set; }
        public PieceColor CheckedKingColor { get; set; }
        public int HalfMoveClock { get; set; }
        public int FullMoveNumber { get; set; }
        public MoveRequest LastMove { get; set; }
    }
}