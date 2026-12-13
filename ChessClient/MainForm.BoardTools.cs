using System.Drawing.Drawing2D;
using Shared;

namespace ChessClient;

public sealed partial class MainForm
{
    private readonly HashSet<int> _marks = [];
    private readonly HashSet<(int From, int To)> _arrows = [];
    private (int From, int To, string? Promotion)? _premove;
    private readonly Label _planned = new() { AutoSize = true, Visible = false, ForeColor = Color.LightSkyBlue };

    private void ClearNotes()
    {
        if (_marks.Count == 0 && _arrows.Count == 0) return;
        _marks.Clear();
        _arrows.Clear();
        _board.Invalidate(true);
    }

    private void ToggleNote(int from, int to)
    {
        if (from == to)
        {
            if (!_marks.Add(from)) _marks.Remove(from);
        }
        else if (!_arrows.Add((from, to))) _arrows.Remove((from, to));
        _board.Invalidate(true);
    }

    private void DrawNotes(Graphics g, Button square, int index)
    {
        if (_marks.Contains(index))
        {
            using var fill = new SolidBrush(Color.FromArgb(115, 225, 67, 40));
            g.FillRectangle(fill, square.ClientRectangle);
        }
        if (_arrows.Count == 0) return;
        PointF Center(int boardIndex)
        {
            var cell = _squares[ScreenToBoardIndex(boardIndex)];
            return new(cell.Left + cell.Width / 2f - square.Left, cell.Top + cell.Height / 2f - square.Top);
        }
        g.SmoothingMode = SmoothingMode.AntiAlias;
        using var tip = new AdjustableArrowCap(3, 3, true);
        using var pen = new Pen(Color.FromArgb(205, 247, 132, 27), Math.Max(2, square.Width * .105f))
            { StartCap = LineCap.Round, CustomEndCap = tip };
        foreach (var (from, to) in _arrows) g.DrawLine(pen, Center(from), Center(to));
    }

    private void CancelPremove()
    {
        _premove = null;
        _planned.Visible = false;
    }

    protected override bool ProcessCmdKey(ref Message msg, Keys keyData)
    {
        if (keyData != Keys.Escape || !_gameView.Visible) return base.ProcessCmdKey(ref msg, keyData);
        CancelPremove();
        ClearNotes();
        _selectedIndex = null;
        RefreshSquareColors();
        return true;
    }

    private void TryPremove()
    {
        if (_premove is not { } plan || _busy || _reconnecting != null || _match is not { Status: "active" } state
            || IsAmIWhite(state) != (state.SideToMove == "white")) return;
        CancelPremove();
        RefreshSquareColors();
        string from = IndexToAlgebraic(plan.From), to = IndexToAlgebraic(plan.To);
        if (!state.LegalMoves.Split(' ').Contains(from + to))
        {
            Notify("Đã hủy nước đặt trước vì không còn hợp lệ.");
            return;
        }
        _ = SendMoveAsync(new(state.MatchId, state.Version, from, to, plan.Promotion));
    }

    private Task SendMoveAsync(MoveRequest move) => RunBusyAsync(async () =>
    {
        var reply = await RequestAsync("Move", move);
        if (reply.Ok == true) ApplyState(reply.Read<MatchState>(), trackMove: true);
        else if (reply.Code == "OUT_OF_SYNC") await MatchCommandAsync("GetState");
    });
}
