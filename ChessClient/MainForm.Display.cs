namespace ChessClient;

public sealed partial class MainForm
{
    private GameSettings _settings = GameSettings.Load(null, new());
    private BoardTheme Palette => BoardTheme.All[_settings.Theme];
    private readonly Label _latency = new() { AutoSize = true, Anchor = AnchorStyles.None, ForeColor = Color.Silver };
    private readonly System.Windows.Forms.Timer _pingTimer = new() { Interval = 5000 };
    private readonly System.Windows.Forms.Timer _toastTimer = new() { Interval = 3200 };
    private readonly Label _toast = new() { AutoSize = true, Padding = new(14, 10, 14, 10), MaximumSize = new(380, 0),
        BackColor = Color.FromArgb(55, 78, 43), ForeColor = Color.White, Visible = false };
    private SettingsForm? _settingsDialog;
    private bool _pingInProgress;
    private Size _lockedSize;

    // Form.MinimumSize is capped at the Windows work area, which excludes the taskbar.
    protected override void SetBoundsCore(int x, int y, int width, int height, BoundsSpecified specified)
    {
        if (!_lockedSize.IsEmpty && WindowState == FormWindowState.Normal)
        {
            width = _lockedSize.Width;
            height = _lockedSize.Height;
        }
        base.SetBoundsCore(x, y, width, height, specified);
    }

    private void BuildWindowBar()
    {
        var bar = new TableLayoutPanel { Dock = DockStyle.Top, Height = 42, Padding = new(12,0,0,0), ColumnCount = 5,
            RowCount = 1, BackColor = Color.FromArgb(26,25,23) };
        bar.ColumnStyles.Add(new(SizeType.Percent, 100));
        for (int i = 1; i < 5; i++) bar.ColumnStyles.Add(new(SizeType.AutoSize));
        var title = new Label { ForeColor = Color.WhiteSmoke,
            Dock = DockStyle.Fill, TextAlign = ContentAlignment.MiddleLeft, Font = new("Segoe UI", 10, FontStyle.Bold) };
        void UpdateTitle()
        {
            string suffix = _port.Value == 9000 ? "" : $"   /   Cổng {_port.Value}";
            title.Text = "♞   CỜ VUA TRỰC TUYẾN   /   NT106" + suffix;
            Text = "Cờ vua trực tuyến NT106" + suffix;
        }
        _port.ValueChanged += (_, _) => UpdateTitle();
        UpdateTitle();
        Point? drag = null;
        title.MouseDown += (_, e) => { if (_settings.Width > 0 && e.Button == MouseButtons.Left) drag = e.Location; };
        title.MouseUp += (_, _) => drag = null;
        title.MouseMove += (_, e) =>
        {
            if (drag is Point p && e.Button == MouseButtons.Left) Location = new(Left + e.X - p.X, Top + e.Y - p.Y);
        };
        Button Tool(string text, string name, Action command)
        {
            var button = new Button { Text = text, AccessibleName = name, FlatStyle = FlatStyle.Flat, BackColor = bar.BackColor,
                ForeColor = Color.WhiteSmoke, Cursor = Cursors.Hand, Dock = DockStyle.Fill, Margin = new(0), Width = text.Length > 2 ? 118 : 48 };
            button.FlatAppearance.BorderSize = 0;
            button.FlatAppearance.MouseOverBackColor = text == "×" ? Color.Firebrick : CardDark;
            button.Click += (_, _) => command();
            return button;
        }
        bar.Controls.AddRange([title, _latency, Tool("⚙  Cài đặt", "Cài đặt", OpenSettings),
            Tool("-", "Thu nhỏ", () => WindowState = FormWindowState.Minimized), Tool("×", "Đóng", Close)]);
        Controls.Add(bar);
        Controls.Add(_toast);
        _toast.BringToFront();
        _toastTimer.Tick += (_, _) => { _toastTimer.Stop(); _toast.Visible = false; };
        _pingTimer.Tick += async (_, _) => await CheckPingAsync();
        _pingTimer.Start();
        FormClosed += (_, _) => { _pingTimer.Dispose(); _toastTimer.Dispose(); };
    }

    private async Task CheckPingAsync()
    {
        if (_pingInProgress || _user == null || _connection is not { IsConnected: true } connection) return;
        _pingInProgress = true;
        try
        {
            using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(3));
            var watch = System.Diagnostics.Stopwatch.StartNew();
            var reply = await connection.RequestAsync("Ping", new { }, timeout.Token);
            if (connection != _connection || IsDisposed || reply.Ok != true) return;
            long ms = watch.ElapsedMilliseconds;
            _latency.Text = $"●  {ms} ms    ";
            _latency.ForeColor = ms < 80 ? AccentGreen : ms < 180 ? Color.Gold : Color.Coral;
        }
        catch (Exception e) when (e is IOException or OperationCanceledException or TimeoutException or ObjectDisposedException or System.Net.Sockets.SocketException)
        { if (!IsDisposed && connection == _connection) _latency.Text = "- ms"; }
        finally { _pingInProgress = false; }
    }

    private void Notify(string text, bool error = false)
    {
        _toastTimer.Stop();
        _toast.BackColor = error ? Color.FromArgb(130,55,46) : Color.FromArgb(55,78,43);
        _toast.Text = text;
        _toast.Visible = true;
        _toast.Location = new(ClientSize.Width - _toast.Width - LogicalToDeviceUnits(18), LogicalToDeviceUnits(54));
        _toast.BringToFront();
        _toastTimer.Start();
    }

    private Size[] Resolutions(Screen display)
    {
        Size[] choices = [new(960,600), new(1024,640), new(1152,720), new(1280,720), new(1280,800), new(1366,768),
            new(1440,900), new(1600,900), new(1680,1050), new(1920,1080), new(1920,1200), new(2048,1280),
            new(2304,1440), new(2560,1440), new(2560,1600), new(3200,1800), new(3840,2160)];
        var area = display.WorkingArea;
        return [Size.Empty, ..choices.Where(s => s.Width >= LogicalToDeviceUnits(960) && s.Height >= LogicalToDeviceUnits(540)
            && s.Width <= area.Width && s.Height <= area.Height)];
    }

    private void ApplyResolution(Screen display)
    {
        var size = new Size(_settings.Width, _settings.Height);
        if (!Resolutions(display).Contains(size))
        {
            size = Size.Empty;
            _settings = _settings with { Width = 0, Height = 0 };
        }
        var area = display.WorkingArea;
        var target = size.IsEmpty ? display.Bounds : new Rectangle(area.Left + (area.Width - size.Width) / 2,
            area.Top + (area.Height - size.Height) / 2, size.Width, size.Height);
        _lockedSize = target.Size;
        Bounds = target;
    }

    private void LoadPreferences()
    {
        var defaults = GameSettings.Load(null, new());
        var profile = _user == null ? defaults : GameSettings.Load(_user.Id, defaults);
        // Keep the current window size until the player changes it explicitly.
        _settings = profile with { Width = _settings.Width, Height = _settings.Height };
        RefreshSquareColors();
    }

    private void OpenSettings()
    {
        var display = Screen.FromControl(this);
        using var dialog = new SettingsForm(_settings, Resolutions(display), display.Bounds.Size);
        _settingsDialog = dialog;
        try { if (dialog.ShowDialog(this) != DialogResult.OK) return; }
        finally { _settingsDialog = null; }
        var next = dialog.Selection;
        try
        {
            if (_user != null) next.Save(_user.Id);
            var defaults = _user == null ? next : GameSettings.Load(null, new()) with { Width = next.Width, Height = next.Height };
            defaults.Save(null);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        { Notify("Không lưu được cài đặt trên máy.", true); return; }
        bool resize = next.Width != _settings.Width || next.Height != _settings.Height;
        _settings = next;
        if (resize) ApplyResolution(display);
        RefreshSquareColors();
        Notify("Đã lưu cài đặt.");
    }
}
