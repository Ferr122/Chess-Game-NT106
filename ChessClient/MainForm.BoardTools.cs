using System.Drawing.Drawing2D;
using Shared;

namespace ChessClient;

public sealed partial class MainForm
{
    private readonly HashSet<int> _marks = [];
    private readonly HashSet<(int From, int To)> _arrows = [];
    private readonly PremoveQueue _premoves = new();
    private readonly HashSet<int> _targets = [];
    private string DisplayBoard => _premoves.Board ?? _currentBoard;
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
            DrawMarker(g, square, index, Color.FromArgb(195, 225, 67, 40));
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

    private void DrawMarker(Graphics g, Button square, int index, Color color)
    {
        float size = Math.Min(square.ClientSize.Width, square.ClientSize.Height);
        float x = square.ClientSize.Width / 2f, y = square.ClientSize.Height / 2f;
        g.SmoothingMode = SmoothingMode.AntiAlias;
        if (DisplayBoard[index] == '.')
        {
            using var brush = new SolidBrush(color);
            float r = size * .155f;
            g.FillEllipse(brush, x - r, y - r, 2 * r, 2 * r);
        }
        else
        {
            using var pen = new Pen(color, Math.Max(1, size * .085f));
            float r = size * .45f;
            g.DrawEllipse(pen, x - r, y - r, 2 * r, 2 * r);
        }
    }

    private void RefreshPlanLabel()
    {
        _planned.Visible = _premoves.Count > 0;
        if (_premoves.Count == 0) return;
        var next = _premoves.Next;
        _planned.Text = $"Đặt trước ({_premoves.Count}): {IndexToAlgebraic(next.From)} → {IndexToAlgebraic(next.To)}   •   Esc để hủy";
    }

    private void CancelPremove()
    {
        _premoves.Clear();
        RefreshPlanLabel();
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
        if (_premoves.Count == 0 || _busy || _reconnecting != null || _match is not { Status: "active" } state
            || IsAmIWhite(state) != (state.SideToMove == "white")) return;
        var plan = _premoves.Dequeue();
        string from = IndexToAlgebraic(plan.From), to = IndexToAlgebraic(plan.To);
        if (!state.LegalMoves.Split(' ').Contains(from + to))
        {
            CancelPremove();
            RefreshSquareColors();
            Notify("Đã hủy chuỗi đặt trước vì nước tiếp theo không còn hợp lệ.");
            return;
        }
        RefreshPlanLabel();
        RefreshSquareColors();
        _ = SendMoveAsync(new(state.MatchId, state.Version, from, to, plan.Promotion));
    }

    private Task SendMoveAsync(MoveRequest move) => RunBusyAsync(async () =>
    {
        bool accepted = false;
        try
        {
            var reply = await RequestAsync("Move", move);
            if (reply.Ok == true)
            {
                ApplyState(reply.Read<MatchState>(), trackMove: true);
                accepted = true;
            }
            else if (reply.Code == "OUT_OF_SYNC") await MatchCommandAsync("GetState");
        }
        finally
        {
            if (!accepted) { CancelPremove(); RefreshSquareColors(); }
        }
    });
}
