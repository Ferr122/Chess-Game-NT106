using ChessSever;
using ChessSever.Services;

namespace ChessDashboard;

internal sealed class DashboardForm : Form
{
    private static readonly Color Surface = Color.FromArgb(50, 48, 45);
    private static readonly Color Green = Color.FromArgb(157, 204, 104);
    private readonly Label _status = new() { AutoSize = true, ForeColor = Green, Text = "Đang khởi động…", Anchor = AnchorStyles.Left };
    private readonly Label _feedback = new() { AutoSize = true, ForeColor = Color.Wheat, Anchor = AnchorStyles.Left };
    private readonly ListView _players = Table("Người chơi", "Trạng thái", "Vi phạm (1 giờ)", "Quyền nhắn tin");
    private readonly ListView _events = Table("Thời gian", "Hoạt động", "Phiên / Ván", "Chi tiết");
    private readonly Label[] _counts = new Label[5];
    private readonly Button _warn = Command("Nhắc nhở"), _mute = Command("Khóa nhắn tin 15 phút"), _unmute = Command("Mở nhắn tin");
    private readonly Button _shutdown = Command("Dừng máy chủ");
    private readonly CheckBox _onlyViolations = new() { Text = "Chỉ xem vi phạm và xử lý", AutoSize = true, Anchor = AnchorStyles.Left };
    private readonly System.Windows.Forms.Timer _poll = new() { Interval = 2000 };
    private readonly CancellationTokenSource _stop = new();
    private ServerMonitor? _monitor;
    private bool _busy, _finished;
    private Activity[] _history = [];

    public DashboardForm(string[] args)
    {
        Text = "Quản lý máy chủ cờ vua - NT106";
        AutoScaleDimensions = new(96, 96);
        AutoScaleMode = AutoScaleMode.Dpi;
        Font = new("Segoe UI", 10);
        BackColor = Color.FromArgb(32, 30, 28);
        ForeColor = Color.WhiteSmoke;
        StartPosition = FormStartPosition.CenterScreen;
        var grid = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 1, RowCount = 7, Padding = new(16) };
        grid.ColumnStyles.Add(new(SizeType.Percent, 100));
        for (int row = 0; row < 7; row++) grid.RowStyles.Add(row is 3 or 6 ? new(SizeType.Percent, 50) : new(SizeType.AutoSize));
        _shutdown.ForeColor = Color.LightCoral;
        _shutdown.Click += (_, _) =>
        {
            if (_finished) { Close(); return; }
            if (MessageBox.Show(this, "Dừng máy chủ sẽ hủy các ván đang chơi. Bạn muốn dừng ngay?", Text,
                MessageBoxButtons.YesNo, MessageBoxIcon.Question, MessageBoxDefaultButton.Button2) != DialogResult.Yes) return;
            _shutdown.Enabled = false;
            _status.Text = "Đang lưu các ván và dừng máy chủ…";
            _poll.Stop();
            _stop.Cancel();
        };
        grid.Controls.Add(Row(Heading("♞   Quản lý máy chủ"), _status, _shutdown), 0, 0);
        var cards = new TableLayoutPanel { Dock = DockStyle.Fill, AutoSize = true, ColumnCount = 5, RowCount = 1 };
        string[] titles = ["Kết nối", "Trực tuyến", "Ván đang chơi", "Đang xem", "Đang chờ"];
        for (int i = 0; i < titles.Length; i++)
        {
            cards.ColumnStyles.Add(new(SizeType.Percent, 20));
            var box = new FlowLayoutPanel { AutoSize = true, Dock = DockStyle.Fill, BackColor = Surface,
                FlowDirection = FlowDirection.TopDown, WrapContents = false, Padding = new(10,6,10,6) };
            _counts[i] = new Label { AutoSize = true, ForeColor = Green, Font = new("Segoe UI", 17, FontStyle.Bold), Text = "0" };
            box.Controls.AddRange([new Label { Text = titles[i], AutoSize = true }, _counts[i]]);
            cards.Controls.Add(box, i, 0);
        }
        grid.Controls.Add(cards, 0, 1);
        grid.Controls.Add(Row(Heading("Người chơi"), _feedback), 0, 2);
        grid.Controls.Add(_players, 0, 3);
        grid.Controls.Add(Row(_warn, _mute, _unmute), 0, 4);
        grid.Controls.Add(Row(Heading("Nhật ký hoạt động"), _onlyViolations), 0, 5);
        grid.Controls.Add(_events, 0, 6);
        Controls.Add(grid);
        _onlyViolations.CheckedChanged += (_, _) => ShowActivity();
        _players.SelectedIndexChanged += (_, _) => UpdateButtons();
        _warn.Click += async (_, _) => await ActAsync(ModerationAction.Warn);
        _mute.Click += async (_, _) => await ActAsync(ModerationAction.Mute);
        _unmute.Click += async (_, _) => await ActAsync(ModerationAction.Unmute);
        UpdateButtons();
        _poll.Tick += async (_, _) => await RefreshAsync();
        Shown += async (_, _) => await StartAsync(args);
        FormClosing += (_, e) =>
        {
            if (_finished || e.CloseReason != CloseReason.UserClosing) return;
            e.Cancel = true;
            WindowState = FormWindowState.Minimized;
        };
        FormClosed += (_, _) => { _poll.Dispose(); _stop.Dispose(); };
    }

    protected override void OnLoad(EventArgs e)
    {
        base.OnLoad(e);
        var area = Screen.FromControl(this).WorkingArea;
        Size Fit(int width, int height) => new(Math.Min(area.Width, LogicalToDeviceUnits(width)),
            Math.Min(area.Height, LogicalToDeviceUnits(height)));
        MinimumSize = Fit(800, 500);
        Size = Fit(1080, 710);
        Location = new(area.Left + (area.Width - Width) / 2, area.Top + (area.Height - Height) / 2);
    }

    private static Label Heading(string text) => new() { AutoSize = true, Text = text, Font = new("Segoe UI", 13, FontStyle.Bold), Margin = new(0,6,16,6) };
    private static Button Command(string text) => new() { AutoSize = true, Text = text, FlatStyle = FlatStyle.Flat,
        BackColor = Surface, ForeColor = Green, Padding = new(6,2,6,2), Margin = new(3,4,6,4) };
    private static FlowLayoutPanel Row(params Control[] children)
    {
        var row = new FlowLayoutPanel { Dock = DockStyle.Fill, AutoSize = true, Margin = new(0) };
        row.Controls.AddRange(children);
        return row;
    }

    private static ListView Table(params string[] columns)
    {
        var table = new ListView { Dock = DockStyle.Fill, View = View.Details, BackColor = Surface, ForeColor = Color.WhiteSmoke,
            BorderStyle = BorderStyle.None, MultiSelect = false, FullRowSelect = true, HideSelection = false, HeaderStyle = ColumnHeaderStyle.Nonclickable };
        foreach (string column in columns) table.Columns.Add(column);
        table.Resize += (_, _) =>
        {
            int width = Math.Max(1, table.ClientSize.Width - SystemInformation.VerticalScrollBarWidth - 6);
            int[] sizes = [23, 25, 23, 29];
            for (int i = 0; i < columns.Length; i++)
            {
                int header = TextRenderer.MeasureText(columns[i], table.Font).Width + table.LogicalToDeviceUnits(12);
                table.Columns[i].Width = Math.Max(header, width * sizes[i] / 100);
            }
        };
        return table;
    }

    private async Task StartAsync(string[] args)
    {
        try
        {
            await Task.Run(() => ServerHost.RunAsync(args, _stop.Token, (monitor, address) => BeginInvoke(() =>
            {
                _monitor = monitor;
                _status.Text = $"● Đang chạy   {address}";
                _poll.Start();
                _ = RefreshAsync();
            })));
            _finished = true;
            Close();
        }
        catch (Exception ex)
        {
            _finished = true;
            _poll.Stop();
            _status.ForeColor = Color.LightCoral;
            _status.Text = $"Máy chủ đã dừng ({ex.GetType().Name}). Kiểm tra cổng và dữ liệu.";
            Console.Error.WriteLine(_status.Text);
            _shutdown.Text = "Đóng";
            _shutdown.Enabled = true;
            UpdateButtons();
        }
    }

    private PlayerStatus? Selected => _players.SelectedItems.Count == 1 ? _players.SelectedItems[0].Tag as PlayerStatus : null;
    private void UpdateButtons()
    {
        var player = Selected;
        bool ready = !_finished && !_busy && player != null;
        bool muted = player?.Restriction?.Until > DateTimeOffset.UtcNow;
        _warn.Enabled = ready && player?.Status != "Ngoại tuyến";
        _mute.Enabled = ready && !muted;
        _unmute.Enabled = ready && muted;
    }

    private async Task ActAsync(ModerationAction action)
    {
        if (_busy || _monitor == null || Selected is not { } player) return;
        _busy = true;
        UpdateButtons();
        try
        {
            bool ok = await _monitor.ModerateAsync(player.User.Id, action, _stop.Token);
            _feedback.Text = ok ? $"Đã xử lý yêu cầu cho {player.User.Username}." : "Người chơi đã rời máy chủ.";
        }
        catch (Exception) { _feedback.Text = "Không thể xử lý yêu cầu. Hãy thử lại."; }
        finally { _busy = false; UpdateButtons(); }
        await RefreshAsync();
    }

    private bool _loading;
    private async Task RefreshAsync()
    {
        if (_monitor == null || _busy || _loading || _stop.IsCancellationRequested) return;
        _loading = true;
        try
        {
            var data = await _monitor.SnapshotAsync(_stop.Token);
            if (_stop.IsCancellationRequested || _busy) return;
            int[] counts = [data.Connections, data.Online, data.Active, data.Watching, data.Waiting];
            for (int i = 0; i < counts.Length; i++) _counts[i].Text = counts[i].ToString();
            var selected = Selected?.User.Id;
            int top = _players.TopItem?.Index ?? 0;
            _players.BeginUpdate();
            _players.Items.Clear();
            foreach (var p in data.Players)
            {
                var until = p.Restriction?.Until;
                bool muted = until > DateTimeOffset.UtcNow;
                string permission = muted ? $"Khóa đến {until!.Value.LocalDateTime:HH:mm:ss}" : "Được nhắn tin";
                var row = new ListViewItem(new[] { p.User.Username, p.Status, (p.Restriction?.Count ?? 0).ToString(), permission })
                    { Tag = p, ForeColor = muted ? Color.LightCoral : Color.WhiteSmoke };
                _players.Items.Add(row);
                row.Selected = p.User.Id == selected;
            }
            _players.EndUpdate();
            if (top < _players.Items.Count) _players.TopItem = _players.Items[top];
            UpdateButtons();
            if (!_history.SequenceEqual(data.Activity)) { _history = data.Activity; ShowActivity(); }
        }
        catch (Exception) { if (!_stop.IsCancellationRequested) _feedback.Text = "Chưa tải được dữ liệu. Đang thử lại…"; }
        finally { _loading = false; }
    }

    private void ShowActivity()
    {
        var previous = _events.TopItem?.Index > 0 ? _events.TopItem.Tag : null;
        _events.BeginUpdate();
        _events.Items.Clear();
        foreach (var entry in _history)
        {
            bool moderation = entry.Action is "Warn" or "Mute" or "Unmute" or "Violation";
            if (_onlyViolations.Checked && !moderation) continue;
            string action = entry.Action switch
            {
                "Warn" => "Nhắc nhở", "Mute" => "Khóa nhắn tin", "Unmute" => "Mở nhắn tin", "Violation" => "Tin nhắn vi phạm",
                "Listening" => "Máy chủ sẵn sàng", "Connected" => "Kết nối", "Disconnected" => "Ngắt kết nối",
                "PlayerOnline" => "Đăng nhập", "MatchFound" => "Ghép cặp", "MatchEnded" => "Kết thúc ván",
                "MoveApplied" => "Đi quân", "Watch" => "Vào xem", "StopWatching" => "Rời bàn xem",
                "MatchResumed" => "Tiếp tục ván", "ReconnectPending" => "Chờ kết nối lại", "RequestRejected" => "Từ chối yêu cầu",
                "FindMatch" => "Tìm đối thủ", "Ready" => "Sẵn sàng", "Chat" or "LobbyChat" => "Nhắn tin",
                "StartPractice" => "Chơi với máy", "CreateRoom" => "Tạo phòng", "JoinRoom" => "Vào phòng",
                "InviteFriend" => "Mời bạn chơi", "DeclineInvite" => "Từ chối lời mời chơi",
                "Register" => "Đăng ký", "Resign" => "Đầu hàng", "Rematch" => "Tái đấu", "Login" => "Xác nhận đăng nhập",
                _ => entry.Action
            };
            string key = entry.Match == "-" ? entry.Session : entry.Match;
            var item = new ListViewItem(new[] { entry.Time.LocalDateTime.ToString("dd/MM HH:mm:ss"), action,
                key[..Math.Min(key.Length, 10)], entry.Code }) { Tag = entry, ForeColor = moderation ? Color.Wheat : Color.WhiteSmoke };
            _events.Items.Add(item);
        }
        _events.EndUpdate();
        if (previous != null && _events.Items.Cast<ListViewItem>().FirstOrDefault(i => Equals(i.Tag, previous)) is { } row)
            _events.TopItem = row;
    }
}
