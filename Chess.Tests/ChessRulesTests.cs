using ChessSever.Game;

namespace Chess.Tests;

internal static class ChessRulesTests
{
    public static Task PremovesAsync()
    {
        var queue = new ChessClient.PremoveQueue();
        bool Add(string from, string to, string? promotion = null) => queue.Enqueue(new(Square(from), Square(to), promotion));
        var board = Position("4k3/1p6/8/8/8/8/1P6/4K3", "black").Board;
        queue.Rebuild(board, true, "");
        Check.That(!queue.Targets(Square("b2")).Contains(Square("b1")) && !Add("b2", "b1", "q")
            && !Add("b2", "b8", "q") && !Add("b2", "b5"), "Invalid white pawn premove");
        Check.That(Add("b2", "b4") && Add("b4", "b5") && queue.Count == 2 && queue.Board![Square("b5")] == 'P', "Chained pawn preview");
        Check.That(queue.Dequeue().From == Square("b2") && queue.Next.From == Square("b4"), "Premove order");
        Check.That(!queue.Rebuild(board, true, "") && queue.Count == 0, "Broken chain survived rebase");
        queue.Rebuild(board, false, "");
        Check.That(!Add("b7", "b8", "n") && !Add("b7", "b1", "n") && Add("b7", "b5"), "Invalid black pawn premove");
        queue.Clear();
        queue.Rebuild(Position("4k3/1P6/8/8/8/8/8/4K2R", "white").Board, true, "K");
        Check.That(Add("b7", "b8", "n") && Add("b8", "c6") && queue.Board![Square("c6")] == 'N', "Underpromotion preview");
        Check.That(Add("e1", "g1") && Add("f1", "f2"), "Cannot move rook after queued castle");
        return Task.CompletedTask;
    }

    public static Task LegalMovesAsync()
    {
        var rules = new StandardChessRules();
        ChessPosition initial = rules.InitialPosition();
        Check.That(CountLeaves(rules, initial, 1) == 20, "Initial legal moves must be 20");
        Check.That(CountLeaves(rules, initial, 2) == 400, "Initial perft(2) must be 400");
        Check.That(CountLeaves(rules, initial, 3) == 8902, "Initial perft(3) must be 8902");
        var kiwipete = Position("r3k2r/p1ppqpb1/bn2pnp1/3PN3/1p2P3/2N2Q1p/PPPBBPPP/R3K2R", "white", "KQkq");
        Check.That(CountLeaves(rules, kiwipete, 1) == 48, "Kiwipete legal moves must be 48");
        Check.That(CountLeaves(rules, kiwipete, 2) == 2039, "Kiwipete perft(2) must be 2039");
        Check.That(initial == rules.InitialPosition(), "Checking moves mutated the original position");
        foreach (var move in new[] { ("e2", "e5"), ("c1", "h6"), ("e1", "e2"), ("e7", "e5"), ("a9", "a4") })
            Check.That(!rules.TryMove(initial, move.Item1, move.Item2, null).Accepted, "Illegal move accepted: " + move);

        var pinned = Position("4r1k1/8/8/8/8/8/4R3/4K3", "white");
        Check.That(!rules.TryMove(pinned, "e2", "d2", null).Accepted, "Pinned piece exposed its king");
        var checkedPosition = Position("4r1k1/8/8/8/8/8/8/R3K3", "white");
        Check.That(rules.IsInCheck(checkedPosition), "Check not detected");
        Check.That(!rules.TryMove(checkedPosition, "a1", "a2", null).Accepted, "Unrelated move ignored check");
        Check.That(rules.TryMove(checkedPosition, "e1", "d1", null).Accepted, "Legal escape from check rejected");
        return Task.CompletedTask;
    }

    public static Task SpecialMovesAsync()
    {
        var rules = new StandardChessRules();
        var castle = Position("r3k2r/8/8/8/8/8/8/R3K2R", "white", "KQkq");
        var kingSide = Move(rules, castle, "e1g1");
        Check.That(kingSide.Board[6] == 'K' && kingSide.Board[5] == 'R'
            && kingSide.Board[4] == '.' && kingSide.Board[7] == '.' && kingSide.CastlingRights == "kq", "Kingside castle failed");
        var queenSide = Move(rules, castle, "e1c1");
        Check.That(queenSide.Board[2] == 'K' && queenSide.Board[3] == 'R' && queenSide.Board[0] == '.', "Queenside castle failed");
        var blackCastle = Move(rules, kingSide, "e8c8");
        Check.That(blackCastle.Board[58] == 'k' && blackCastle.Board[59] == 'r', "Black castle failed");
        foreach (string fen in new[]
        {
            "k3r3/8/8/8/8/8/8/4K2R", // In check.
            "k4r2/8/8/8/8/8/8/4K2R", // Transit square attacked.
            "k5r1/8/8/8/8/8/8/4K2R"  // Destination attacked.
        })
            Check.That(!rules.TryMove(Position(fen, "white", "K"), "e1", "g1", null).Accepted, "Illegal castle accepted");
        var returnedKing = Move(rules, castle, "e1f1");
        returnedKing = Move(rules, returnedKing, "e8f8");
        returnedKing = Move(rules, returnedKing, "f1e1");
        returnedKing = Move(rules, returnedKing, "f8e8");
        Check.That(!rules.TryMove(returnedKing, "e1", "g1", null).Accepted, "King regained castling rights");
        var capturedRook = Move(rules, castle, "a1a8");
        Check.That(capturedRook.CastlingRights == "Kk", "Rook move/capture did not clear castling rights");

        var ep = Position("4k3/3p4/8/4P3/8/8/8/4K3", "black");
        ep = Move(rules, ep, "d7d5");
        var captured = Move(rules, ep, "e5d6");
        Check.That(captured.Board[Square("d5")] == '.' && captured.Board[Square("d6")] == 'P'
            && captured.EnPassantSquare is null, "En passant failed");
        var expired = Move(rules, Move(rules, ep, "e1f1"), "e8f8");
        Check.That(!rules.TryMove(expired, "e5", "d6", null).Accepted, "En passant rights did not expire");
        var epPin = Move(rules, Position("k3r3/3p4/8/4P3/8/8/8/4K3", "black"), "d7d5");
        Check.That(!rules.TryMove(epPin, "e5", "d6", null).Accepted, "En passant illegally exposed king");

        foreach (string piece in new[] { "q", "r", "b", "n" })
        {
            var promoted = rules.TryMove(Position("7k/P7/8/8/8/8/8/7K", "white"), "a7", "a8", piece);
            Check.That(promoted.Accepted && promoted.Position.Board[56] == char.ToUpperInvariant(piece[0]), "Promotion failed: " + piece);
        }
        var autoQueen = rules.TryMove(Position("7k/P7/8/8/8/8/8/7K", "white"), "a7", "a8", null);
        Check.That(autoQueen.Accepted && autoQueen.Position.Board[56] == 'Q', "Default queen promotion failed");
        var blackPromotion = rules.TryMove(Position("7k/8/8/8/8/8/p7/7K", "black"), "a2", "a1", "n");
        Check.That(blackPromotion.Accepted && blackPromotion.Position.Board[0] == 'n', "Black promotion failed");
        Check.That(!rules.TryMove(rules.InitialPosition(), "e2", "e4", "q").Accepted, "Promotion on regular move accepted");
        Check.That(!rules.TryMove(Position("7k/P7/8/8/8/8/8/7K", "white"), "a7", "a8", "k").Accepted, "Promotion to king accepted");
        return Task.CompletedTask;
    }

    public static Task EndingsAsync()
    {
        var rules = new StandardChessRules();
        var position = rules.InitialPosition();
        foreach (string move in new[] { "f2f3", "e7e5", "g2g4" }) position = Move(rules, position, move);
        var mate = rules.TryMove(position, "d8", "h4", null);
        Check.That(mate.Accepted && mate.EndReason == "Checkmate" && mate.WinnerColor == "black"
            && rules.IsInCheck(mate.Position), "Fool's mate not detected");
        Check.That(CountLeaves(rules, mate.Position, 1) == 0, "Checkmated side still has a legal move");

        position = rules.InitialPosition();
        foreach (string move in new[] { "e2e4", "e7e5", "d1h5", "b8c6", "f1c4", "g8f6" })
            position = Move(rules, position, move);
        var whiteMate = rules.TryMove(position, "h5", "f7", null);
        Check.That(whiteMate.EndReason == "Checkmate" && whiteMate.WinnerColor == "white", "Scholar's mate not detected");

        var escape = rules.TryMove(Position("k7/8/1QK5/8/8/8/8/8", "white"), "b6", "a6", null);
        Check.That(escape.Accepted && rules.IsInCheck(escape.Position) && escape.EndReason is null,
            "Check with a legal escape was called mate");
        var stalemate = rules.TryMove(Position("k7/8/1QK5/8/8/8/8/8", "white"), "b6", "c7", null);
        Check.That(stalemate.Accepted && stalemate.EndReason == "Stalemate" && stalemate.WinnerColor is null
            && !rules.IsInCheck(stalemate.Position), "Stalemate was not a draw");
        var material = rules.TryMove(Position("7k/8/8/8/8/8/8/K1B5", "white"), "c1", "d2", null);
        Check.That(material.Accepted && material.EndReason == "InsufficientMaterial" && material.WinnerColor is null,
            "King and bishop against king should be drawn");
        return Task.CompletedTask;
    }

    private static ChessPosition Move(StandardChessRules rules, ChessPosition position, string move)
    {
        MoveOutcome outcome = rules.TryMove(position, move[..2], move[2..4], move.Length == 5 ? move[4..] : null);
        Check.That(outcome.Accepted, $"Expected legal move {move}: {outcome.Error}");
        return outcome.Position;
    }

    private static int CountLeaves(StandardChessRules rules, ChessPosition position, int depth)
    {
        if (depth == 0) return 1;
        int total = 0;
        for (int source = 0; source < 64; source++)
        {
            char piece = position.Board[source];
            if (position.SideToMove == "white" ? piece is < 'A' or > 'Z' : piece is < 'a' or > 'z') continue;
            for (int target = 0; target < 64; target++)
            {
                bool promotes = char.ToUpperInvariant(piece) == 'P' && target / 8 is 0 or 7;
                foreach (string? promotion in promotes ? new[] { "q", "r", "b", "n" } : new string?[] { null })
                {
                    var outcome = rules.TryMove(position, Name(source), Name(target), promotion);
                    if (outcome.Accepted) total += CountLeaves(rules, outcome.Position, depth - 1);
                }
            }
        }
        return total;
    }

    internal static ChessPosition Position(string layout, string side, string castling = "")
    {
        var board = new char[64];
        Array.Fill(board, '.');
        string[] ranks = layout.Split('/');
        Check.That(ranks.Length == 8, "Bad test board");
        for (int i = 0; i < 8; i++)
        {
            int file = 0;
            foreach (char piece in ranks[i])
                if (piece is >= '1' and <= '8') file += piece - '0';
                else board[(7 - i) * 8 + file++] = piece;
            Check.That(file == 8, "Bad test rank");
        }
        return new(new string(board), side, 0, castling);
    }

    private static int Square(string name) => (name[1] - '1') * 8 + name[0] - 'a';
    private static string Name(int square) => $"{(char)('a' + square % 8)}{square / 8 + 1}";
}
