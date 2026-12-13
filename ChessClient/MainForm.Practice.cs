using Shared;

namespace ChessClient;

public sealed partial class MainForm
{
    private readonly ComboBox _difficulty = new() { DropDownStyle = ComboBoxStyle.DropDownList, Width = 184,
        AccessibleName = "Độ khó", Margin = new(5,7,5,0) };
    private readonly Label _messageTitle = new() { Font = new("Segoe UI", 9.5f, FontStyle.Bold), ForeColor = Color.White,
        AutoSize = true, Margin = new(0, 0, 0, 6) };
    private Button _hint = null!, _undo = null!, _practiceTab = null!, _newGame = null!;
    private readonly List<PlayedMove> _played = [];
    private string SelectedColor => _roomColor.SelectedIndex switch { 1 => "white", 2 => "black", _ => "random" };
    private bool PracticeSelected => _mode.SelectedIndex == 2;

    private async Task StartPracticeAsync()
    {
        var reply = await RequestAsync("StartPractice", new PracticeRequest(SelectedColor, _difficulty.SelectedIndex + 1));
        if (reply.Ok != true) Notify(reply.Message ?? "Chưa thể bắt đầu ván cờ.", true);
    }

    private async Task HintAsync()
    {
        if (_match is not { Mode: "practice", Status: "active" } state) return;
        var reply = await RequestAsync("Hint", new PracticeAction(state.MatchId, state.Version));
        if (reply.Ok != true || _match != state) return;
        string move = reply.Read<MoveHint>().Uci;
        static int Square(char file, char rank) => (rank - '1') * 8 + file - 'a';
        int from = Square(move[0], move[1]), to = Square(move[2], move[3]);
        string piece = char.ToUpperInvariant(state.Board[from]) switch
        {
            'K' => "vua", 'Q' => "hậu", 'R' => "xe", 'B' => "tượng", 'N' => "mã", _ => "tốt"
        };
        string promote = move[4..] switch { "q" => ", phong hậu", "r" => ", phong xe", "b" => ", phong tượng", "n" => ", phong mã", _ => "" };
        _arrows.Add((from, to));
        _board.Invalidate(true);
        AddMessage($"Thử đưa {piece} từ {move[..2]} đến {move[2..4]}{promote}.");
    }

    private async Task UndoAsync()
    {
        if (_match is not { Mode: "practice", Status: "active" } state) return;
        var reply = await RequestAsync("Undo", new PracticeAction(state.MatchId, state.Version));
        if (reply.Ok == true) ApplyState(reply.Read<MatchState>(), trackMove: true);
    }

    private void ResetMoves()
    {
        _played.Clear();
        _moveList.Items.Clear();
        _lastFromIndex = _lastToIndex = null;
        _capturedWhite = _capturedBlack = _captured.Text = "";
        _currentBoard = ReplayPage.InitialBoard;
    }

    private void RestoreMoves(IEnumerable<PlayedMove> moves)
    {
        ResetMoves();
        foreach (var move in moves)
        {
            AppendMove(move);
            _currentBoard = move.Board;
        }
    }
}
