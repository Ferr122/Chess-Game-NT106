using Shared;
using Shared.Networking;

namespace ChessClient;

internal sealed class ReviewForm : Form
{
    private readonly GameSummary _game;
    private readonly BoardTheme _theme;
    private readonly PlayedMove[] _moves;
    private readonly ChessConnection _connection;
    private readonly List<Evaluation> _scores = [];
    private readonly ListBox _list = new() { Dock = DockStyle.Fill, IntegralHeight = false };
    private readonly Label _detail = new() { AutoSize = true, ForeColor = Color.YellowGreen, Padding = new(4) };
    private readonly TextBox _coach = new() { ReadOnly = true, Multiline = true, ScrollBars = ScrollBars.Vertical, Dock = DockStyle.Fill };
    private readonly Panel _graph = new() { Dock = DockStyle.Fill };
    private readonly Panel _board = new() { Dock = DockStyle.Fill };
    private readonly CancellationTokenSource _stop = new();

    public ReviewForm(GameSummary game, string start, PlayedMove[] moves, ChessConnection connection, BoardTheme theme)
    {
        _game = game;
        _theme = theme;
        _moves = moves;
        _connection = connection;
        Text = $"Phân tích   •   {game.White}   {game.Result}   {game.Black}";
        BackColor = Color.FromArgb(38,36,33);
        ForeColor = Color.White;
        Font = new("Segoe UI", 10);
        StartPosition = FormStartPosition.CenterParent;
        FormBorderStyle = FormBorderStyle.FixedDialog;
        MaximizeBox = MinimizeBox = false;
        AutoScaleDimensions = new(96, 96);
        AutoScaleMode = AutoScaleMode.Dpi;
        Load += (_, _) =>
        {
            var area = Screen.FromControl(Owner ?? this).WorkingArea;
            Size = new(Math.Min(area.Width, LogicalToDeviceUnits(1120)), Math.Min(area.Height, LogicalToDeviceUnits(760)));
            CenterToParent();
        };
        var layout = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 2, RowCount = 2, Padding = new(12) };
        layout.ColumnStyles.Add(new(SizeType.Percent, 58));
        layout.ColumnStyles.Add(new(SizeType.Percent, 42));
        layout.RowStyles.Add(new(SizeType.Percent, 100));
        layout.RowStyles.Add(new(SizeType.AutoSize));
        var info = new TableLayoutPanel { ColumnCount = 1, RowCount = 4, Dock = DockStyle.Fill };
        info.RowStyles.Add(new(SizeType.Percent, 18));
        info.RowStyles.Add(new(SizeType.Percent, 46));
        info.RowStyles.Add(new(SizeType.AutoSize));
        info.RowStyles.Add(new(SizeType.Percent, 36));
        foreach (var c in new Control[] { _list, _coach, _graph }) { c.BackColor = Color.FromArgb(55,52,49); c.ForeColor = Color.White; }
        info.Controls.AddRange([_graph, _list, _detail, _coach]);
        _board.Resize += (_, _) => _board.Invalidate();
        _board.Paint += (_, e) => DrawBoard(e.Graphics, _list.SelectedIndex <= 0 ? start : moves[_list.SelectedIndex-1].Board);
        _graph.Paint += (_, e) => DrawGraph(e.Graphics);
        _graph.Resize += (_, _) => _graph.Invalidate();
        _graph.Click += (_, e) => { if (e is MouseEventArgs mouse) _list.SelectedIndex = mouse.X * moves.Length / Math.Max(1, _graph.Width); };
        _list.Items.Add("Vị trí ban đầu");
        foreach (var m in moves) _list.Items.Add($"{(m.Ply+1)/2}{(m.Ply%2 == 1 ? "." : "...")}  {m.San}     {m.Uci}");
        _list.SelectedIndexChanged += (_, _) => UpdateMove();
        _list.SelectedIndex = moves.Length;
        var bar = new FlowLayoutPanel { Dock = DockStyle.Fill, AutoSize = true };
        Button Add(string title, EventHandler click)
        {
            var b = new Button { AutoSize = true, Text = title, BackColor = Color.FromArgb(63,86,44), FlatStyle = FlatStyle.Flat, Padding = new(5) };
            b.Click += click;
            bar.Controls.Add(b);
            return b;
        }
        Add("|◀", (_, _) => _list.SelectedIndex = 0);
        Add("◀", (_, _) => _list.SelectedIndex = Math.Max(0, _list.SelectedIndex-1));
        Add("▶", (_, _) => _list.SelectedIndex = Math.Min(moves.Length, _list.SelectedIndex+1));
        Add("▶|", (_, _) => _list.SelectedIndex = moves.Length);
        Add("Phân tích", async (s, _) => await AnalyzeAsync((Button)s!)).Enabled = moves.Length > 0;
        Add("Lưu ván cờ", (_, _) => Export());
        Add("Đóng", (_, _) => Close());
        layout.Controls.Add(_board,0,0);
        layout.Controls.Add(info,1,0);
        layout.Controls.Add(bar,0,1);
        layout.SetColumnSpan(bar,2);
        Controls.Add(layout);
        FormClosed += (_, _) => _stop.Cancel();
    }

    private void DrawBoard(Graphics g, string board)
    {
        DrawPosition(g, _board.ClientSize, _theme, board, _list.SelectedIndex > 0 ? _moves[_list.SelectedIndex-1].Uci : "", false);
    }

    internal static void DrawPosition(Graphics g, Size bounds, BoardTheme theme, string board, string uci, bool flipped)
    {
        int size = Math.Min(bounds.Width, bounds.Height) / 8;
        if (size < 2) return;
        using var font = new Font("Segoe UI Symbol", size * .72f, GraphicsUnit.Pixel);
        using var center = new StringFormat { Alignment = StringAlignment.Center, LineAlignment = StringAlignment.Center };
        using var dark = new SolidBrush(theme.Dark);
        using var light = new SolidBrush(theme.Light);
        for (int i=0; i<64; i++)
        {
            int f = i%8, r = i/8;
            var rect = new Rectangle((bounds.Width-size*8)/2+(flipped ? 7-f : f)*size, (bounds.Height-size*8)/2+(flipped ? r : 7-r)*size, size, size);
            g.FillRectangle(uci.Contains($"{(char)('a'+f)}{r+1}") ? Brushes.Khaki : (f+r)%2 == 0 ? dark : light, rect);
            int index = "KQRBNP".IndexOf(char.ToUpperInvariant(board[i]));
            if (index < 0) continue;
            string piece = "♚♛♜♝♞♟"[index].ToString();
            g.DrawString(piece, font, Brushes.Black, rect, center);
            if (char.IsUpper(board[i])) { rect.Offset(-1,-2); g.DrawString(piece, font, Brushes.White, rect, center); }
        }
    }

    private void DrawGraph(Graphics g)
    {
        int w = _graph.Width, mid = _graph.Height/2;
        g.DrawLine(Pens.Gray, 0, mid, w, mid);
        if (_scores.Count == 0) return;
        float step = (float)w/_scores.Count;
        foreach (var s in _scores)
        {
            float height = Math.Clamp(s.Score/600f, -1, 1)*mid;
            g.FillRectangle(height > 0 ? Brushes.WhiteSmoke : Brushes.Coral, (s.Ply-1)*step, mid-Math.Max(0,height), step+1, Math.Abs(height));
        }
        float x = _list.SelectedIndex*step;
        g.DrawLine(Pens.Gold, x, 0, x, mid*2);
    }

    private void UpdateMove()
    {
        int ply = _list.SelectedIndex;
        _detail.Text = ply <= 0 ? "Vị trí ban đầu" : _moves[ply-1].San;
        if (ply > 0 && ply <= _scores.Count)
        {
            var s = _scores[ply-1];
            string quality = s.Loss switch { >= 250 => "Sai lầm lớn", >= 120 => "Sai lầm", >= 50 => "Chưa chính xác", _ => "Tốt" };
            string value = Math.Abs(s.Score) >= 10000 ? (s.Score > 0 ? "Trắng chiếu hết" : "Đen chiếu hết") : $"{s.Score/100.0:+0.00;-0.00;0.00}";
            _detail.Text += $"   {quality}  •  {value}\nNước gợi ý   {s.Best}";
        }
        _board.Invalidate();
        _graph.Invalidate();
    }

    private async Task AnalyzeAsync(Button button)
    {
        button.Enabled = false;
        _scores.Clear();
        _coach.Text = "Đang phân tích ván cờ…";
        try
        {
            while (!_stop.IsCancellationRequested)
            {
                var packet = await _connection.RequestAsync("Review", new ReplayRequest(_game.MatchId, _scores.Count), _stop.Token);
                if (packet.Ok != true) { _coach.Text = packet.Message; return; }
                var page = packet.Read<ReviewPage>();
                if (page.Status == "pending") { await Task.Delay(800, _stop.Token); continue; }
                if (page.Status != "ready" || page.Scores.Length == 0) { _coach.Text = "Phân tích chưa khả dụng."; return; }
                _scores.AddRange(page.Scores);
                if (_scores.Count < page.Count) continue;
                string Accuracy(int side)
                {
                    var rows = _scores.Where(s => s.Ply%2 == side).ToArray();
                    return rows.Length == 0 ? "-" : $"{rows.Average(s => 100*Math.Exp(-s.Loss/250.0)):F1}%";
                }
                _coach.Text = $"Độ chính xác ước tính   Trắng {Accuracy(1)}   Đen {Accuracy(0)}\r\n\r\n" +
                    (page.Comment.Length > 0 ? ReviewPage.PlainDashes(page.Comment) : "Chọn một nước trong danh sách để xem đánh giá và nước đi gợi ý.");
                UpdateMove();
                break;
            }
        }
        catch (Exception e) when (e is IOException or OperationCanceledException or TimeoutException)
        { if (!IsDisposed) _coach.Text = "Không tải được phân tích."; }
        finally { if (!IsDisposed) button.Enabled = true; }
    }

    private void Export()
    {
        using var save = new SaveFileDialog { Filter = "PGN|*.pgn", FileName = $"{_game.White}-{_game.Black}.pgn" };
        if (save.ShowDialog(this) != DialogResult.OK) return;
        string moves = string.Join(' ', _moves.Select(m => m.Ply%2 == 1 ? $"{(m.Ply+1)/2}. {m.San}" : m.San));
        try
        {
            File.WriteAllText(save.FileName, $"[Event \"NT106\"]\n[Site \"Online\"]\n[Date \"{_game.Ended:yyyy.MM.dd}\"]\n[Round \"-\"]\n" +
                $"[White \"{_game.White}\"]\n[Black \"{_game.Black}\"]\n[Result \"{_game.Result}\"]\n\n{moves} {_game.Result}\n");
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { MessageBox.Show(this, e.Message); }
    }
}
