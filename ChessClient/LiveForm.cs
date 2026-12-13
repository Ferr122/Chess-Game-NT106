using Shared;

namespace ChessClient;

internal sealed class LiveForm : Form
{
    private readonly Panel _board = new() { Dock = DockStyle.Fill };
    private readonly Label _top = PlayerLabel(), _bottom = PlayerLabel();
    private readonly Label _status = new() { AutoSize = true, ForeColor = Color.YellowGreen, Padding = new(6,10,6,10) };
    private readonly ListBox _moves = new() { Dock = DockStyle.Fill, BackColor = Color.FromArgb(52,50,47), ForeColor = Color.White,
        IntegralHeight = false, BorderStyle = BorderStyle.None };
    private readonly System.Windows.Forms.Timer _timer = new() { Interval = 200 };
    private LivePosition? _position;
    private bool _flipped;

    private static Label PlayerLabel() => new() { Dock = DockStyle.Fill, AutoSize = true, Padding = new(8),
        Font = new("Segoe UI", 12, FontStyle.Bold), BackColor = Color.FromArgb(52,50,47) };

    public LiveForm(BoardTheme theme)
    {
        Text = "Xem trực tiếp";
        BackColor = Color.FromArgb(38,36,33);
        ForeColor = Color.White;
        Font = new("Segoe UI", 10);
        AutoScaleDimensions = new(96,96);
        AutoScaleMode = AutoScaleMode.Dpi;
        StartPosition = FormStartPosition.CenterParent;
        FormBorderStyle = FormBorderStyle.FixedDialog;
        MaximizeBox = MinimizeBox = false;
        Load += (_, _) =>
        {
            var area = Screen.FromControl(Owner ?? this).WorkingArea;
            Size = new(Math.Min(area.Width, LogicalToDeviceUnits(1050)), Math.Min(area.Height, LogicalToDeviceUnits(760)));
            CenterToParent();
        };
        var grid = new TableLayoutPanel { Dock = DockStyle.Fill, Padding = new(12), RowCount = 3, ColumnCount = 2 };
        grid.ColumnStyles.Add(new(SizeType.Percent, 68));
        grid.ColumnStyles.Add(new(SizeType.Percent, 32));
        grid.RowStyles.Add(new(SizeType.AutoSize));
        grid.RowStyles.Add(new(SizeType.Percent, 100));
        grid.RowStyles.Add(new(SizeType.AutoSize));
        var actions = new FlowLayoutPanel { AutoSize = true, Dock = DockStyle.Fill };
        var flip = new Button { Text = "Đổi góc nhìn", FlatStyle = FlatStyle.Flat, AutoSize = true };
        var leave = new Button { Text = "Rời bàn", FlatStyle = FlatStyle.Flat, AutoSize = true, BackColor = Color.FromArgb(77,120,46) };
        flip.Click += (_, _) => { _flipped = !_flipped; UpdateClocks(); _board.Invalidate(); };
        leave.Click += (_, _) => Close();
        CancelButton = leave;
        actions.Controls.AddRange([flip, leave]);
        grid.Controls.Add(_top,0,0);
        grid.Controls.Add(_board,0,1);
        grid.Controls.Add(_bottom,0,2);
        grid.Controls.Add(_status,1,0);
        grid.Controls.Add(_moves,1,1);
        grid.Controls.Add(actions,1,2);
        Controls.Add(grid);
        _board.Resize += (_, _) => _board.Invalidate();
        _board.Paint += (_, e) =>
        {
            if (_position is { } p) ReviewForm.DrawPosition(e.Graphics, _board.ClientSize, theme, p.Board, p.LastMove ?? "", _flipped);
        };
        _timer.Tick += (_, _) => UpdateClocks();
    }

    public void ShowNotice(string message) => MessageBox.Show(this, message, "Thông báo từ quản trị viên");

    public static string Clock(LiveGame game, bool white)
    {
        long elapsed = game.TurnStartedMs > 0 && white == (game.SideToMove == "white")
            ? Math.Max(0, DateTimeOffset.UtcNow.ToUnixTimeMilliseconds() - game.TurnStartedMs) : 0;
        long seconds = Math.Max(0, (MatchMode.ClockMs - (white ? game.WhiteMs : game.BlackMs) - elapsed + 999) / 1000);
        return $"{seconds / 60:00}:{seconds % 60:00}";
    }

    private void UpdateClocks()
    {
        if (_position is not { } p) return;
        var game = p.Game;
        var white = _flipped ? _top : _bottom;
        var black = _flipped ? _bottom : _top;
        white.Text = $"♔  {game.White}   •   {game.WhiteElo} Elo       {Clock(game, true)}";
        black.Text = $"♚  {game.Black}   •   {game.BlackElo} Elo       {Clock(game, false)}";
    }

    public void Display(LivePosition position)
    {
        if (IsDisposed || _position?.Version >= position.Version) return;
        _position = position;
        var game = position.Game;
        Text = $"Xem trực tiếp   •   {MatchMode.Title(game.Mode)}   •   {game.White} - {game.Black}";
        _status.Text = position.Result switch
        {
            "*" => "Ván đấu đã hủy", "1-0" => "Trắng thắng   1-0", "0-1" => "Đen thắng   0-1", "1/2-1/2" => "Hòa cờ",
            _ => (game.SideToMove == "white" ? "Lượt Trắng" : "Lượt Đen") + (position.InCheck ? "   •   Chiếu" : "")
        };
        _timer.Enabled = position.Result == null;
        UpdateClocks();
        _moves.BeginUpdate();
        _moves.Items.Clear();
        int ply = game.Ply - position.Notation.Length;
        if (ply > 0) _moves.Items.Add("40 lượt gần nhất");
        foreach (string san in position.Notation)
        {
            _moves.Items.Add($"  {ply / 2 + 1}{(ply % 2 == 0 ? "." : "...")}   {san}");
            ply++;
        }
        if (_moves.Items.Count > 0) _moves.TopIndex = _moves.Items.Count - 1;
        _moves.EndUpdate();
        _board.Invalidate();
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing) _timer.Dispose();
        base.Dispose(disposing);
    }
}
