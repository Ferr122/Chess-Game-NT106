using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;

namespace Chess.Shared
{
    public class ChessBoard
    {
        public Piece?[,] Grid { get; private set; } = new Piece?[8, 8];
        public PieceColor CurrentTurn { get; private set; } = PieceColor.White;
        public GameStatus Status { get; private set; } = GameStatus.InProgress;
        public PieceColor Winner { get; private set; } = PieceColor.None;
        public PieceColor CheckedKingColor { get; private set; } = PieceColor.None;
        public Position? EnPassantTarget { get; private set; } = null;
        public MoveRequest? LastMove { get; private set; }

        // Đếm số nửa nước đi kể từ lần ăn quân hoặc đi Tốt gần nhất (100 half-moves = 50 nước)
        public int HalfMoveClock { get; private set; } = 0;
        public int FullMoveNumber { get; private set; } = 1;

        // Lưu lịch sử chữ ký bàn cờ để xét hòa do lặp lại 3 lần
        private readonly Dictionary<string, int> _positionHistory = new Dictionary<string, int>();

        public ChessBoard() : this(true) { }

        private ChessBoard(bool initialize)
        {
            if (initialize) InitializeBoard();
        }

        public ChessBoard(Piece?[,] grid, PieceColor turn, Position? enPassantTarget)
        {
            if (grid.GetLength(0) != 8 || grid.GetLength(1) != 8) throw new ArgumentException(nameof(grid));
            Grid = grid;
            CurrentTurn = turn;
            EnPassantTarget = enPassantTarget;
            RecordCurrentPosition();
        }

        public void InitializeBoard()
        {
            Grid = new Piece?[8, 8];
            SetupBackRank(0, PieceColor.Black);
            SetupBackRank(7, PieceColor.White);

            for (int col = 0; col < 8; col++)
            {
                Grid[1, col] = new Piece(PieceType.Pawn, PieceColor.Black);
                Grid[6, col] = new Piece(PieceType.Pawn, PieceColor.White);
            }

            CurrentTurn = PieceColor.White;
            Status = GameStatus.InProgress;
            Winner = PieceColor.None;
            CheckedKingColor = PieceColor.None;
            EnPassantTarget = null;
            LastMove = null;
            HalfMoveClock = 0;
            FullMoveNumber = 1;

            _positionHistory.Clear();
            RecordCurrentPosition();
        }

        private void SetupBackRank(int row, PieceColor color)
        {
            PieceType[] order =
            {
                PieceType.Rook, PieceType.Knight, PieceType.Bishop, PieceType.Queen,
                PieceType.King, PieceType.Bishop, PieceType.Knight, PieceType.Rook
            };
            for (int col = 0; col < 8; col++)
                Grid[row, col] = new Piece(order[col], color);
        }

        // Phiên bản trả về kết quả chi tiết (rất tiện cho Server/UI báo lỗi rõ ràng)
        public MoveResult TryMakeMoveWithResult(Position from, Position to, PieceType promotionType = PieceType.Queen)
        {
            if (IsGameOver())
            {
                return new MoveResult
                {
                    IsSuccess = false,
                    Reason = "Ván đấu đã kết thúc.",
                    BoardState = ToDto()
                };
            }

            if (!from.IsValid() || !to.IsValid())
            {
                return new MoveResult
                {
                    IsSuccess = false,
                    Reason = "Tọa độ ô cờ không hợp lệ.",
                    BoardState = ToDto()
                };
            }

            if (from == to)
            {
                return new MoveResult
                {
                    IsSuccess = false,
                    Reason = "Ô xuất phát và ô đích trùng nhau.",
                    BoardState = ToDto()
                };
            }

            Piece? piece = Grid[from.Row, from.Col];
            if (piece == null)
            {
                return new MoveResult
                {
                    IsSuccess = false,
                    Reason = "Không có quân cờ tại ô xuất phát.",
                    BoardState = ToDto()
                };
            }

            if (piece.Color != CurrentTurn)
            {
                return new MoveResult
                {
                    IsSuccess = false,
                    Reason = "Chưa đến lượt của màu quân này.",
                    BoardState = ToDto()
                };
            }

            List<Position> legalMoves = GetLegalMoves(from);
            if (!legalMoves.Contains(to))
            {
                return new MoveResult
                {
                    IsSuccess = false,
                    Reason = "Nước đi vi phạm luật cờ vua hoặc làm Vua bị chiếu.",
                    BoardState = ToDto()
                };
            }

            bool isCapture = IsCaptureMove(from, to, piece);
            bool isPawnMove = piece.Type == PieceType.Pawn;

            ExecuteMoveInternal(from, to, promotionType);

            // Cập nhật bộ đếm 50 nước & số lượt
            if (isPawnMove || isCapture)
                HalfMoveClock = 0;
            else
                HalfMoveClock++;

            if (CurrentTurn == PieceColor.Black)
                FullMoveNumber++;

            // Chuyển lượt
            CurrentTurn = (CurrentTurn == PieceColor.White) ? PieceColor.Black : PieceColor.White;
            LastMove = new MoveRequest { From = from, To = to, PromotionType = promotionType };

            // Ghi nhận thế cờ hiện tại cho luật lặp 3 lần
            RecordCurrentPosition();

            // Cập nhật trạng thái ván đấu
            UpdateGameStatus();

            return new MoveResult
            {
                IsSuccess = true,
                Reason = "OK",
                BoardState = ToDto()
            };
        }

        // Giữ nguyên hàm bool để tương thích ngược nếu đã gọi ở chỗ khác
        public bool TryMakeMove(Position from, Position to, PieceType promotionType = PieceType.Queen)
        {
            return TryMakeMoveWithResult(from, to, promotionType).IsSuccess;
        }

        public bool IsGameOver()
        {
            return Status == GameStatus.Checkmate ||
                   Status == GameStatus.Stalemate ||
                   Status == GameStatus.DrawInsufficientMaterial ||
                   Status == GameStatus.DrawFiftyMoveRule ||
                   Status == GameStatus.DrawThreefoldRepetition;
        }

        private bool IsCaptureMove(Position from, Position to, Piece movingPiece)
        {
            if (Grid[to.Row, to.Col] is { } target && target.Color != movingPiece.Color)
                return true;

            if (movingPiece.Type == PieceType.Pawn && EnPassantTarget.HasValue && to == EnPassantTarget.Value)
                return true;

            return false;
        }

        private void ExecuteMoveInternal(Position from, Position to, PieceType promotionType)
        {
            Piece? piece = Grid[from.Row, from.Col];
            if (piece == null) return;

            // Bắt tốt qua đường (En Passant)
            if (piece.Type == PieceType.Pawn && EnPassantTarget.HasValue && to == EnPassantTarget.Value)
            {
                int capturedPawnRow = (piece.Color == PieceColor.White) ? to.Row + 1 : to.Row - 1;
                if (capturedPawnRow >= 0 && capturedPawnRow < 8)
                    Grid[capturedPawnRow, to.Col] = null;
            }

            // Cập nhật mục tiêu En Passant nếu Tốt đi 2 ô
            if (piece.Type == PieceType.Pawn && Math.Abs(to.Row - from.Row) == 2)
                EnPassantTarget = new Position((from.Row + to.Row) / 2, from.Col);
            else
                EnPassantTarget = null;

            // Nhập thành (Castling)
            if (piece.Type == PieceType.King && Math.Abs(to.Col - from.Col) == 2)
            {
                bool isKingSide = to.Col > from.Col;
                int rookFromCol = isKingSide ? 7 : 0;
                int rookToCol = isKingSide ? 5 : 3;
                Piece? rook = Grid[from.Row, rookFromCol];
                Grid[from.Row, rookToCol] = rook;
                Grid[from.Row, rookFromCol] = null;
                if (rook != null) rook.HasMoved = true;
            }

            // Di chuyển quân chính
            Grid[to.Row, to.Col] = piece;
            Grid[from.Row, from.Col] = null;
            piece.HasMoved = true;

            // Phong cấp Tốt (Promotion)
            if (piece.Type == PieceType.Pawn && (to.Row == 0 || to.Row == 7))
            {
                piece.Type = (promotionType == PieceType.None ||
                              promotionType == PieceType.King ||
                              promotionType == PieceType.Pawn)
                    ? PieceType.Queen
                    : promotionType;
            }
        }

        // Preview consecutive moves by one side without changing turns or recording game history.
        public bool TryPreviewMove(Position from, Position to, PieceType promotion)
        {
            if (!from.IsValid() || Grid[from.Row, from.Col]?.Color != CurrentTurn || !GetLegalMoves(from).Contains(to))
                return false;
            ExecuteMoveInternal(from, to, promotion);
            EnPassantTarget = null;
            return true;
        }

        public List<Position> GetLegalMoves(Position from)
        {
            if (!from.IsValid()) return new List<Position>();

            Piece? piece = Grid[from.Row, from.Col];
            if (piece == null) return new List<Position>();

            var pseudoMoves = GetPseudoLegalMoves(from);
            var legalMoves = new List<Position>();

            foreach (var to in pseudoMoves)
            {
                if (Grid[to.Row, to.Col]?.Type == PieceType.King) continue;
                ChessBoard simulatedBoard = Clone(false);
                simulatedBoard.ExecuteMoveInternal(from, to, PieceType.Queen);

                if (!simulatedBoard.IsKingInCheck(piece.Color))
                {
                    legalMoves.Add(to);
                }
            }

            return legalMoves;
        }

        public bool IsKingInCheck(PieceColor kingColor)
        {
            Position kingPos = FindKing(kingColor);
            if (!kingPos.IsValid()) return false;

            PieceColor opponentColor = (kingColor == PieceColor.White) ? PieceColor.Black : PieceColor.White;

            for (int r = 0; r < 8; r++)
            {
                for (int c = 0; c < 8; c++)
                {
                    Piece? p = Grid[r, c];
                    if (p != null && p.Color == opponentColor)
                    {
                        var attacks = GetPseudoLegalMoves(new Position(r, c), ignoreCastling: true);
                        if (attacks.Contains(kingPos))
                            return true;
                    }
                }
            }
            return false;
        }

        private void UpdateGameStatus()
        {
            bool inCheck = IsKingInCheck(CurrentTurn);
            CheckedKingColor = inCheck ? CurrentTurn : PieceColor.None;

            bool hasAnyLegalMove = false;
            for (int r = 0; r < 8; r++)
            {
                for (int c = 0; c < 8; c++)
                {
                    Piece? p = Grid[r, c];
                    if (p != null && p.Color == CurrentTurn)
                    {
                        if (GetLegalMoves(new Position(r, c)).Count > 0)
                        {
                            hasAnyLegalMove = true;
                            break;
                        }
                    }
                }
                if (hasAnyLegalMove) break;
            }

            Winner = PieceColor.None;

            if (!hasAnyLegalMove)
            {
                if (inCheck)
                {
                    Status = GameStatus.Checkmate;
                    Winner = (CurrentTurn == PieceColor.White) ? PieceColor.Black : PieceColor.White;
                }
                else
                {
                    Status = GameStatus.Stalemate;
                }
                return;
            }

            if (IsInsufficientMaterial())
            {
                Status = GameStatus.DrawInsufficientMaterial;
                return;
            }

            if (IsThreefoldRepetition())
            {
                Status = GameStatus.DrawThreefoldRepetition;
                return;
            }

            if (HalfMoveClock >= 100)
            {
                Status = GameStatus.DrawFiftyMoveRule;
                return;
            }

            Status = inCheck ? GameStatus.Check : GameStatus.InProgress;
        }

        private bool IsInsufficientMaterial()
        {
            var pieces = new List<(Piece Piece, int Row, int Col)>();
            for (int r = 0; r < 8; r++)
                for (int c = 0; c < 8; c++)
                    if (Grid[r, c] is { } piece)
                        pieces.Add((piece, r, c));

            // Chỉ còn 2 Vua
            if (pieces.Count == 2) return true;

            // 2 Vua + 1 Mã hoặc 1 Tượng
            if (pieces.Count == 3 && pieces.Any(x => x.Piece.Type == PieceType.Bishop || x.Piece.Type == PieceType.Knight))
                return true;

            // Kể cả khi có thêm tượng do phong cấp.
            var others = pieces.Where(x => x.Piece.Type != PieceType.King).ToArray();
            return others.All(x => x.Piece.Type == PieceType.Bishop) &&
                others.Select(x => (x.Row + x.Col) % 2).Distinct().Count() == 1;
        }

        private void RecordCurrentPosition()
        {
            string key = BuildPositionKey();
            if (_positionHistory.ContainsKey(key))
                _positionHistory[key]++;
            else
                _positionHistory[key] = 1;
        }

        private bool IsThreefoldRepetition()
        {
            string key = BuildPositionKey();
            return _positionHistory.TryGetValue(key, out int count) && count >= 3;
        }

        private string BuildPositionKey()
        {
            var sb = new StringBuilder();
            for (int r = 0; r < 8; r++)
            {
                for (int c = 0; c < 8; c++)
                {
                    Piece? p = Grid[r, c];
                    if (p == null)
                    {
                        sb.Append('.');
                    }
                    else
                    {
                        char ch = p.Type switch
                        {
                            PieceType.Pawn => 'P',
                            PieceType.Rook => 'R',
                            PieceType.Knight => 'N',
                            PieceType.Bishop => 'B',
                            PieceType.Queen => 'Q',
                            PieceType.King => 'K',
                            _ => '?'
                        };
                        sb.Append(p.Color == PieceColor.White ? ch : char.ToLower(ch));
                    }
                }
            }

            sb.Append('|').Append(CurrentTurn);
            // Chỉ phân biệt hai thế cờ khi có thể bắt tốt qua đường hợp lệ.
            sb.Append('|').Append(EnPassantTarget is { } ep && CanCaptureEnPassant(ep) ? $"{ep.Row},{ep.Col}" : "-");

            // Quyền nhập thành của 2 bên
            sb.Append('|').Append(CanCastleKingSide(PieceColor.White) ? '1' : '0');
            sb.Append(CanCastleQueenSide(PieceColor.White) ? '1' : '0');
            sb.Append(CanCastleKingSide(PieceColor.Black) ? '1' : '0');
            sb.Append(CanCastleQueenSide(PieceColor.Black) ? '1' : '0');

            return sb.ToString();
        }

        private bool CanCaptureEnPassant(Position target)
        {
            int row = target.Row + (CurrentTurn == PieceColor.White ? 1 : -1);
            foreach (int col in new[] { target.Col - 1, target.Col + 1 })
            {
                var from = new Position(row, col);
                if (from.IsValid() && Grid[row, col] is { Type: PieceType.Pawn } p && p.Color == CurrentTurn
                    && GetLegalMoves(from).Contains(target)) return true;
            }
            return false;
        }

        public string CastlingRights => (CanCastleKingSide(PieceColor.White) ? "K" : "")
            + (CanCastleQueenSide(PieceColor.White) ? "Q" : "")
            + (CanCastleKingSide(PieceColor.Black) ? "k" : "")
            + (CanCastleQueenSide(PieceColor.Black) ? "q" : "");

        private bool CanCastleKingSide(PieceColor color)
        {
            int row = color == PieceColor.White ? 7 : 0;
            Piece? king = Grid[row, 4];
            Piece? rook = Grid[row, 7];
            return king != null && king.Type == PieceType.King && king.Color == color && !king.HasMoved &&
                   rook != null && rook.Type == PieceType.Rook && rook.Color == color && !rook.HasMoved;
        }

        private bool CanCastleQueenSide(PieceColor color)
        {
            int row = color == PieceColor.White ? 7 : 0;
            Piece? king = Grid[row, 4];
            Piece? rook = Grid[row, 0];
            return king != null && king.Type == PieceType.King && king.Color == color && !king.HasMoved &&
                   rook != null && rook.Type == PieceType.Rook && rook.Color == color && !rook.HasMoved;
        }

        private List<Position> GetPseudoLegalMoves(Position from, bool ignoreCastling = false)
        {
            var moves = new List<Position>();
            Piece? p = Grid[from.Row, from.Col];
            if (p == null) return moves;

            switch (p.Type)
            {
                case PieceType.Pawn:
                    AddPawnMoves(from, p, moves);
                    break;
                case PieceType.Rook:
                    AddSlidingMoves(from, p, moves, new[] { (1, 0), (-1, 0), (0, 1), (0, -1) });
                    break;
                case PieceType.Bishop:
                    AddSlidingMoves(from, p, moves, new[] { (1, 1), (1, -1), (-1, 1), (-1, -1) });
                    break;
                case PieceType.Queen:
                    AddSlidingMoves(from, p, moves, new[] { (1, 0), (-1, 0), (0, 1), (0, -1), (1, 1), (1, -1), (-1, 1), (-1, -1) });
                    break;
                case PieceType.Knight:
                    AddStepMoves(from, p, moves, new[] { (2, 1), (2, -1), (-2, 1), (-2, -1), (1, 2), (1, -2), (-1, 2), (-1, -2) });
                    break;
                case PieceType.King:
                    AddStepMoves(from, p, moves, new[] { (1, 0), (-1, 0), (0, 1), (0, -1), (1, 1), (1, -1), (-1, 1), (-1, -1) });
                    if (!ignoreCastling) AddCastlingMoves(from, p, moves);
                    break;
            }
            return moves;
        }

        private void AddPawnMoves(Position from, Piece p, List<Position> moves)
        {
            int dir = (p.Color == PieceColor.White) ? -1 : 1;
            int startRow = (p.Color == PieceColor.White) ? 6 : 1;

            Position oneStep = new Position(from.Row + dir, from.Col);
            if (oneStep.IsValid() && Grid[oneStep.Row, oneStep.Col] == null)
            {
                moves.Add(oneStep);
                Position twoSteps = new Position(from.Row + 2 * dir, from.Col);
                if (from.Row == startRow && Grid[twoSteps.Row, twoSteps.Col] == null)
                    moves.Add(twoSteps);
            }

            int[] captureCols = { from.Col - 1, from.Col + 1 };
            foreach (int col in captureCols)
            {
                Position diag = new Position(from.Row + dir, col);
                if (!diag.IsValid()) continue;

                Piece? target = Grid[diag.Row, diag.Col];
                if (target != null && target.Color != p.Color)
                    moves.Add(diag);
                else if (EnPassantTarget.HasValue && diag == EnPassantTarget.Value)
                    moves.Add(diag);
            }
        }

        private void AddSlidingMoves(Position from, Piece p, List<Position> moves, (int dr, int dc)[] directions)
        {
            foreach (var (dr, dc) in directions)
            {
                int r = from.Row + dr, c = from.Col + dc;
                while (r >= 0 && r < 8 && c >= 0 && c < 8)
                {
                    Piece? target = Grid[r, c];
                    if (target == null)
                        moves.Add(new Position(r, c));
                    else
                    {
                        if (target.Color != p.Color) moves.Add(new Position(r, c));
                        break;
                    }
                    r += dr; c += dc;
                }
            }
        }

        private void AddStepMoves(Position from, Piece p, List<Position> moves, (int dr, int dc)[] offsets)
        {
            foreach (var (dr, dc) in offsets)
            {
                Position next = new Position(from.Row + dr, from.Col + dc);
                if (next.IsValid())
                {
                    Piece? target = Grid[next.Row, next.Col];
                    if (target == null || target.Color != p.Color)
                        moves.Add(next);
                }
            }
        }

        private void AddCastlingMoves(Position from, Piece king, List<Position> moves)
        {
            if (king.HasMoved || from.Col != 4 || from.Row != (king.Color == PieceColor.White ? 7 : 0) || IsKingInCheck(king.Color)) return;

            if (CanCastle(from.Row, 7, new[] { 5, 6 }, king.Color))
                moves.Add(new Position(from.Row, 6));

            if (CanCastle(from.Row, 0, new[] { 1, 2, 3 }, king.Color))
                moves.Add(new Position(from.Row, 2));
        }

        private bool CanCastle(int row, int rookCol, int[] emptyCols, PieceColor color)
        {
            Piece? rook = Grid[row, rookCol];
            if (rook == null || rook.Color != color || rook.Type != PieceType.Rook || rook.HasMoved) return false;

            foreach (int c in emptyCols)
                if (Grid[row, c] != null) return false;

            int step = (rookCol == 7) ? 1 : -1;
            for (int i = 1; i <= 2; i++)
            {
                ChessBoard temp = Clone(false);
                temp.Grid[row, 4 + i * step] = temp.Grid[row, 4];
                temp.Grid[row, 4] = null;
                if (temp.IsKingInCheck(color)) return false;
            }
            return true;
        }

        private Position FindKing(PieceColor color)
        {
            for (int r = 0; r < 8; r++)
                for (int c = 0; c < 8; c++)
                    if (Grid[r, c]?.Type == PieceType.King && Grid[r, c]?.Color == color)
                        return new Position(r, c);
            return new Position(-1, -1);
        }

        public ChessBoard Clone() => Clone(true);

        private ChessBoard Clone(bool includeHistory)
        {
            var copy = new ChessBoard(false)
            {
                CurrentTurn = this.CurrentTurn,
                Status = this.Status,
                Winner = this.Winner,
                CheckedKingColor = this.CheckedKingColor,
                EnPassantTarget = this.EnPassantTarget,
                HalfMoveClock = this.HalfMoveClock,
                FullMoveNumber = this.FullMoveNumber,
                LastMove = this.LastMove
            };

            if (includeHistory)
                foreach (var kvp in _positionHistory)
                    copy._positionHistory[kvp.Key] = kvp.Value;

            for (int r = 0; r < 8; r++)
                for (int c = 0; c < 8; c++)
                    copy.Grid[r, c] = this.Grid[r, c]?.Clone();

            return copy;
        }

        public BoardStateDto ToDto()
        {
            var jaggedGrid = new Piece?[8][];
            for (int r = 0; r < 8; r++)
            {
                jaggedGrid[r] = new Piece?[8];
                for (int c = 0; c < 8; c++)
                    jaggedGrid[r][c] = Grid[r, c]?.Clone();
            }

            return new BoardStateDto
            {
                Grid = jaggedGrid,
                CurrentTurn = this.CurrentTurn,
                Status = this.Status,
                Winner = this.Winner,
                CheckedKingColor = this.CheckedKingColor,
                HalfMoveClock = this.HalfMoveClock,
                FullMoveNumber = this.FullMoveNumber,
                LastMove = this.LastMove
            };
        }
    }
}
