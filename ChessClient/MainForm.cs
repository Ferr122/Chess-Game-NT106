using System.Drawing;
using System.Drawing.Drawing2D;
using System.Net.Sockets;
using System.Security.Authentication;
using Shared;
using Shared.Networking;
using Shared.Protocol;

namespace ChessClient;

public sealed partial class MainForm : Form
{
    private static readonly Color BgDark = Color.FromArgb(38, 36, 33);
    private static readonly Color SurfaceDark = Color.FromArgb(48, 46, 43);
    private static readonly Color CardDark = Color.FromArgb(56, 53, 49);
    private static readonly Color AccentGreen = Color.FromArgb(129, 182, 76);
    private static readonly Color SquareSelected = Color.FromArgb(186, 202, 43);
    private static readonly Color SquareLastMove = Color.FromArgb(205, 210, 106);

    private readonly Panel _authView = new() { Dock = DockStyle.Fill, BackColor = BgDark, AutoScroll = true };
    private readonly Panel _lobbyView = new() { Dock = DockStyle.Fill, BackColor = BgDark, Visible = false };
    private readonly Panel _gameView = new() { Dock = DockStyle.Fill, BackColor = BgDark, Visible = false };

    private readonly TextBox _host = new() { Text = "127.0.0.1", Width = 120, BackColor = BgDark, ForeColor = Color.White };
    private readonly NumericUpDown _port = new() { Minimum = 1, Maximum = 65535, Value = 9000, Width = 75, BackColor = BgDark, ForeColor = Color.White };
    private readonly CheckBox _tls = new() { Text = "TLS", AutoSize = true, ForeColor = Color.Silver };
    private readonly TextBox _pin = new() { Width = 280, PlaceholderText = "SHA-256 chứng chỉ (tùy chọn)", BackColor = BgDark, ForeColor = Color.White };
    private readonly Panel _serverConfigPanel = new() { AutoSize = true, Visible = false };

    private readonly Label _authHeader = new() { Text = "ĐĂNG NHẬP", Font = new Font("Segoe UI", 18, FontStyle.Bold), ForeColor = Color.White, AutoSize = true };
    private readonly TextBox _username = new() { Width = 300, Font = new Font("Segoe UI", 11), BackColor = BgDark, ForeColor = Color.White, BorderStyle = BorderStyle.FixedSingle };
    private readonly TextBox _password = new() { Font = new Font("Segoe UI", 11), UseSystemPasswordChar = true, BackColor = BgDark, ForeColor = Color.White, BorderStyle = BorderStyle.FixedSingle };
    private readonly TextBox _confirmPassword = new() { Width = 300, Font = new Font("Segoe UI", 11), UseSystemPasswordChar = true, BackColor = BgDark, ForeColor = Color.White, BorderStyle = BorderStyle.FixedSingle };
    private readonly TextBox _email = new() { Width = 300, Font = new Font("Segoe UI", 11), BackColor = BgDark, ForeColor = Color.White, BorderStyle = BorderStyle.FixedSingle };
    private readonly TextBox _registrationCode = new() { Width = 140, MaxLength = 6, PlaceholderText = "6 chữ số", BackColor = BgDark, ForeColor = Color.White, BorderStyle = BorderStyle.FixedSingle };
    private RegistrationCodeReceipt? _registrationReceipt;
    private DateTimeOffset _resendAt;
    private readonly Panel _registerFieldsPanel = new() { AutoSize = true, Visible = false };
    private readonly Button _btnSubmitAuth;
    private readonly LinkLabel _lnkSwitchAuthMode = new() { Text = "Chưa có tài khoản? Tạo tài khoản mới", AutoSize = true, LinkColor = AccentGreen, ActiveLinkColor = Color.White };
    private readonly Label _authStatus = new() { AutoSize = true, MaximumSize = new(310, 0), ForeColor = Color.Coral, Text = "" };
    private bool _isRegisterMode;

    private readonly Label _lobbyGreeting = new() { AutoSize = true, Font = new Font("Segoe UI", 18, FontStyle.Bold), ForeColor = Color.White };
    private readonly Label _lobbyConnStatus = new() { AutoSize = true, ForeColor = AccentGreen, Text = "● Đã kết nối" };
    private readonly Button _btnFindOpponent;
    private readonly Button _btnCancelFind;

    private readonly TableLayoutPanel _board = new() { ColumnCount = 9, RowCount = 9, Dock = DockStyle.Fill, Margin = new(0) };
    private readonly Button[] _squares = new Button[64];
    private readonly Label[] _rankLabels = new Label[8];
    private readonly Label[] _fileLabels = new Label[8];

    private readonly Label _topPlayerName = new() { AutoSize = true, Font = new Font("Segoe UI", 11, FontStyle.Bold), ForeColor = Color.White };
    private readonly Label _topClockLabel = new() { AutoSize = true, Font = new Font("Consolas", 13, FontStyle.Bold), Padding = new(10, 4, 10, 4), BackColor = SurfaceDark, ForeColor = Color.Silver, Text = "10:00" };
    private readonly Label _bottomPlayerName = new() { AutoSize = true, Font = new Font("Segoe UI", 11, FontStyle.Bold), ForeColor = Color.White };
    private readonly Label _bottomClockLabel = new() { AutoSize = true, Font = new Font("Consolas", 13, FontStyle.Bold), Padding = new(10, 4, 10, 4), BackColor = SurfaceDark, ForeColor = Color.Silver, Text = "10:00" };

    private readonly Label _matchStatusBanner = new() { AutoSize = true, Font = new Font("Segoe UI", 10, FontStyle.Bold), ForeColor = Color.Gold, Text = "Chờ sẵn sàng..." };
    private readonly Label _material = new() { AutoSize = true, ForeColor = Color.Gainsboro };

    private readonly Button _btnSync;
    private readonly Button _btnSend;
    private readonly Button _btnResign;
    private readonly Button _btnBackLobby;
    private bool _isReady;

    private readonly System.Windows.Forms.Timer _readyTimer = new() { Interval = 1000 };
    private int _readySecondsLeft;

    private readonly Panel _readyOverlay = new()
    {
        AutoSize = true,
        AutoSizeMode = AutoSizeMode.GrowAndShrink,
        MinimumSize = new(460, 0),
        BackColor = Color.FromArgb(42, 40, 37),
        Padding = new(2),
        Visible = false
    };
    private readonly Label _readyTitleLabel = new() { AutoSize = true, Anchor = AnchorStyles.None, TextAlign = ContentAlignment.MiddleCenter, Font = new Font("Segoe UI", 14, FontStyle.Bold), ForeColor = Color.White, Text = "⚔ GHÉP TRẬN THÀNH CÔNG!", Margin = new(24, 18, 24, 6) };
    private readonly Label _readyCountdownLabel = new() { AutoSize = true, Anchor = AnchorStyles.None, TextAlign = ContentAlignment.MiddleCenter, Font = new Font("Segoe UI", 22, FontStyle.Bold), ForeColor = Color.Gold, Margin = new(24, 4, 24, 6) };
    private readonly Label _readyStatusLabel = new() { AutoSize = true, MaximumSize = new(420, 0), Anchor = AnchorStyles.None, TextAlign = ContentAlignment.MiddleCenter, Font = new Font("Segoe UI", 10), ForeColor = Color.Silver, Margin = new(24, 4, 24, 14) };
    private readonly Button _btnOverlayReady;
    private readonly Button _btnOverlayLeave;

    private readonly Panel _resultOverlay = new()
    {
        AutoSize = true,
        AutoSizeMode = AutoSizeMode.GrowAndShrink,
        MinimumSize = new(440, 0),
        BackColor = Color.FromArgb(42, 40, 37),
        Padding = new(2),
        Visible = false
    };
    private readonly Panel _resultAccentBar = new() { Dock = DockStyle.Fill, Height = 8, BackColor = AccentGreen, Margin = new(0) };
    private readonly Label _resultIconLabel = new() { AutoSize = true, Anchor = AnchorStyles.None, TextAlign = ContentAlignment.MiddleCenter, Font = new Font("Segoe UI Symbol", 26, FontStyle.Bold), ForeColor = AccentGreen, Text = "🏆", Margin = new(24, 14, 24, 2) };
    private readonly Label _resultTitleLabel = new() { AutoSize = true, Anchor = AnchorStyles.None, TextAlign = ContentAlignment.MiddleCenter, Font = new Font("Segoe UI", 16, FontStyle.Bold), ForeColor = Color.White, Text = "CHIẾN THẮNG!", Margin = new(24, 4, 24, 4) };
    private readonly Label _resultReasonLabel = new() { AutoSize = true, MaximumSize = new(400, 0), Anchor = AnchorStyles.None, TextAlign = ContentAlignment.MiddleCenter, Font = new Font("Segoe UI", 10), ForeColor = Color.Silver, Text = "Lý do kết thúc", Margin = new(24, 2, 24, 14) };

    private readonly ListBox _moveList = new() { Dock = DockStyle.Fill, BackColor = SurfaceDark, ForeColor = Color.WhiteSmoke, BorderStyle = BorderStyle.None, Font = new Font("Consolas", 10) };
    private readonly ChatPanel _messages = new();
    private readonly TextBox _chat = new() { Dock = DockStyle.Fill, MaxLength = 500, PlaceholderText = "Nhập tin nhắn rồi nhấn Enter", BackColor = BgDark, ForeColor = Color.White, BorderStyle = BorderStyle.FixedSingle };

    private readonly System.Windows.Forms.Timer _clockTimer = new() { Interval = 200 };
    private int _whiteSeconds;
    private int _blackSeconds;

    private readonly List<Button> _actions = [];
    private ChessConnection? _connection;
    private MatchState? _match;
    private UserInfo? _user;
    private bool _busy;
    private int? _selectedIndex;
    private int? _lastFromIndex;
    private int? _lastToIndex;
    private string _currentBoard = new('.', 64);
    private bool _isFlipped;

    public MainForm() : this(null) { }

    internal MainForm(ServerAddress? address)
    {
        SuspendLayout();
        AutoScaleDimensions = new(96, 96);
        AutoScaleMode = AutoScaleMode.Dpi;
        DoubleBuffered = true;
        FormBorderStyle = FormBorderStyle.None;
        MaximizeBox = false;
        SizeGripStyle = SizeGripStyle.Hide;
        Size = new(1220, 820);
        StartPosition = FormStartPosition.CenterScreen;
        BackColor = BgDark;
        Font = new Font("Segoe UI", 10);

        _btnSubmitAuth = StyledButton("ĐĂNG NHẬP", SubmitAuthAsync, AccentGreen, Color.White);
        _btnFindOpponent = StyledButton("⚔   TÌM ĐỐI THỦ", FindMatchAsync, AccentGreen, Color.White);
        _btnCancelFind = StyledButton("✖ HỦY TÌM TRẬN", CancelMatchAsync, Color.FromArgb(180, 55, 55), Color.White);
        _btnCancelFind.Visible = false;

        _btnOverlayReady = StyledButton("✔ SẴN SÀNG", () => MatchCommandAsync("Ready"), AccentGreen, Color.White);
        _btnOverlayLeave = StyledButton("Rời phòng", () => MatchCommandAsync("Resign"), CardDark, Color.Gainsboro);

        _btnSync = StyledButton("Đồng bộ lại", () => MatchCommandAsync("GetState"), CardDark, Color.White);
        _btnSend = StyledButton("Gửi", SendChatAsync, AccentGreen, Color.White);
        _btnResign = StyledButton("🏳 Đầu hàng", ConfirmResignAsync, Color.FromArgb(180, 55, 55), Color.White);
        _btnBackLobby = StyledButton("⬅ Sảnh chờ", ReturnToLobbyAsync, Color.FromArgb(30, 120, 190), Color.White);
        _btnBackLobby.Visible = false;

        if (address != null)
        {
            _host.Text = address.Host;
            _port.Value = address.Port;
            _tls.Checked = true;
            _pin.Text = address.CertificateSha256 ?? "";
        }
        else if (int.TryParse(Environment.GetEnvironmentVariable("CHESS_PORT"), out int port) && port is >= 1 and <= 65535)
            _port.Value = port;
        _clockTimer.Tick += OnClockTick;
        _readyTimer.Tick += OnReadyTick;

        BuildAuthView(address == null);
        BuildLobbyView();
        BuildGameView();
        SetupSocial();

        Controls.Add(_gameView);
        Controls.Add(_lobbyView);
        Controls.Add(_authView);
        BuildWindowBar();
        BuildEffects();
        Load += (_, _) => ApplyResolution(Screen.FromControl(this));
        DpiChanged += (_, _) => Ui(() => ApplyResolution(Screen.FromControl(this)));

        ApplyBoard(new string('.', 64));
        AcceptButton = _btnSubmitAuth;
        ResumeLayout(true);
        FormClosed += (_, _) => { _clockTimer.Dispose(); _readyTimer.Dispose(); _lobbyTimer.Dispose(); };
        FormClosing += OnClosing;
    }

    private sealed class LoginArtPanel : Panel
    {
        private static readonly string[] FeaturePairs =
        [
            "Xếp hạng   •   Phòng riêng",
            "Luyện tập   •   Phân tích ván cờ",
            "Xem trực tiếp   •   Mời bạn chơi"
        ];

        private const double SlideSeconds = 3.8;
        private const double GapSeconds = 0.12;
        private readonly System.Diagnostics.Stopwatch _clock = new();
        private readonly System.Windows.Forms.Timer _timer = new() { Interval = 15 };
        private readonly Font _badgeFont = new("Segoe UI", 9.5f, FontStyle.Bold);
        private Rectangle _badgeStrip;

        public LoginArtPanel()
        {
            DoubleBuffered = true;
            ResizeRedraw = true;
            _timer.Tick += (_, _) =>
            {
                if (!_badgeStrip.IsEmpty) Invalidate(_badgeStrip);
            };
        }

        public void Animate(bool enabled)
        {
            _timer.Enabled = enabled;
            if (enabled) _clock.Start(); else _clock.Stop();
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing)
            {
                _timer.Dispose();
                _badgeFont.Dispose();
            }
            base.Dispose(disposing);
        }

        private void DrawBadge(Graphics g, Brush brush)
        {
            double elapsed = _clock.Elapsed.TotalSeconds;
            double cycle = SlideSeconds + GapSeconds;
            int pass = (int)(elapsed / cycle);
            double t = (elapsed % cycle) / SlideSeconds;
            if (t >= 1) return;

            // Slow down while the full pair is readable in the middle of the strip.
            double progress = t + 0.65 * Math.Sin(Math.Tau * t) / Math.Tau;
            if (pass % 2 != 0) progress = 1 - progress;
            string text = FeaturePairs[pass % FeaturePairs.Length];
            float width = g.MeasureString(text, _badgeFont).Width;
            float x = _badgeStrip.Left - width + (float)progress * (_badgeStrip.Width + width);
            var state = g.Save();
            g.IntersectClip(_badgeStrip);
            g.DrawString(text, _badgeFont, brush, x, _badgeStrip.Top + 2);
            g.Restore(state);
        }

        private Rectangle BoardBounds()
        {
            int tile = Math.Max(8, Math.Min(LogicalToDeviceUnits(66), Math.Min(Width / 9, Height / 11)));
            int size = tile * 6;
            return new((Width - size) / 2, Math.Max(LogicalToDeviceUnits(8), (Height - size - LogicalToDeviceUnits(160)) / 2), size, size);
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            base.OnPaint(e);
            var g = e.Graphics;
            g.SmoothingMode = SmoothingMode.AntiAlias;
            g.TextRenderingHint = System.Drawing.Text.TextRenderingHint.AntiAlias;

            using var green = new SolidBrush(AccentGreen);
            if (_badgeStrip.Contains(e.ClipRectangle)) { DrawBadge(g, green); return; }

            Rectangle board = BoardBounds();
            int tile = board.Width / 6;
            if (board.IntersectsWith(e.ClipRectangle))
            {
                using var light = new SolidBrush(Color.FromArgb(55, 70, 42));
                using var dark = new SolidBrush(Color.FromArgb(44, 42, 39));
                for (int r = 0; r < 6; r++)
                    for (int c = 0; c < 6; c++)
                    {
                        var cell = new Rectangle(board.X + c * tile, board.Y + r * tile, tile, tile);
                        if (cell.IntersectsWith(e.ClipRectangle)) g.FillRectangle((r + c) % 2 == 0 ? light : dark, cell);
                    }

                using var pieceFont = new Font("Segoe UI Symbol", tile * 2.9f, FontStyle.Bold, GraphicsUnit.Pixel);
                SizeF rookSize = g.MeasureString("♜", pieceFont);
                float rookX = board.X + (board.Width - rookSize.Width) / 2f;
                float rookY = board.Y + (board.Height - rookSize.Height) / 2f;
                using var shadowBrush = new SolidBrush(Color.FromArgb(140, 0, 0, 0));
                g.DrawString("♜", pieceFont, shadowBrush, rookX + 5, rookY + 6);
                g.DrawString("♜", pieceFont, green, rookX, rookY);
            }

            int y1 = board.Bottom + LogicalToDeviceUnits(28);
            using var brandFont = new Font("Segoe UI", 22, FontStyle.Bold);
            using var subFont = new Font("Segoe UI", 11);

            string titleText = "CỜ VUA - NT106";
            string subText = "Chơi cùng bạn bè hoặc luyện tập với máy";

            SizeF titleSize = g.MeasureString(titleText, brandFont);
            g.DrawString(titleText, brandFont, Brushes.White, (Width - titleSize.Width) / 2f, y1);

            float y2 = y1 + titleSize.Height + LogicalToDeviceUnits(10);
            SizeF subSize = g.MeasureString(subText, subFont);
            g.DrawString(subText, subFont, Brushes.Silver, (Width - subSize.Width) / 2f, y2);

            int y3 = (int)(y2 + subSize.Height) + LogicalToDeviceUnits(14);
            int stripWidth = Math.Min(Width, LogicalToDeviceUnits(340));
            _badgeStrip = new Rectangle((Width - stripWidth) / 2, y3 - 2, stripWidth, (int)Math.Ceiling(_badgeFont.GetHeight(g)) + 6);
            DrawBadge(g, green);
        }
    }

    private void BuildAuthView(bool allowServerSelection)
    {
        var split = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 2, RowCount = 1, Margin = new(0) };
        split.ColumnStyles.Add(new(SizeType.Percent, 55));
        split.ColumnStyles.Add(new(SizeType.Percent, 45));

        var artPanel = new LoginArtPanel { Dock = DockStyle.Fill, BackColor = Color.FromArgb(30, 28, 26) };
        void UpdateBadgeTimer() => artPanel.Animate(artPanel.Visible && WindowState != FormWindowState.Minimized);
        artPanel.VisibleChanged += (_, _) => UpdateBadgeTimer();
        Resize += (_, _) => UpdateBadgeTimer();

        var rightWrapper = new Panel { Dock = DockStyle.Fill, BackColor = BgDark };

        var card = new FlowLayoutPanel { AutoSize = true, AutoSizeMode = AutoSizeMode.GrowAndShrink, BackColor = SurfaceDark,
            Padding = new(20), FlowDirection = FlowDirection.TopDown, WrapContents = false };
        var stack = card;

        _password.Dock = DockStyle.Fill;
        _password.Margin = new(0);
        var passRow = new TableLayoutPanel { Size = _username.Size, Margin = _username.Margin, ColumnCount = 2, RowCount = 1 };
        card.Layout += (_, _) => passRow.Size = _username.Size;
        passRow.ColumnStyles.Add(new(SizeType.Percent, 100));
        passRow.ColumnStyles.Add(new(SizeType.Absolute, 34));
        passRow.RowStyles.Add(new(SizeType.Percent, 100));
        var btnTogglePass = new Button
        {
            AccessibleName = "Hiện mật khẩu",
            Dock = DockStyle.Fill,
            FlatStyle = FlatStyle.Flat,
            BackColor = CardDark,
            ForeColor = Color.White,
            Margin = new(4, 0, 0, 0)
        };
        btnTogglePass.FlatAppearance.BorderColor = SystemColors.WindowFrame;
        btnTogglePass.Paint += (_, e) =>
        {
            float x = btnTogglePass.ClientSize.Width / 2f, y = btnTogglePass.ClientSize.Height / 2f;
            float r = Math.Min(x, y) * 0.7f;
            var g = e.Graphics;
            g.SmoothingMode = SmoothingMode.AntiAlias;
            using var pen = new Pen(btnTogglePass.ForeColor, Math.Max(1f, r / 7));
            g.DrawBezier(pen, x-r, y, x-r/2, y-r, x+r/2, y-r, x+r, y);
            g.DrawBezier(pen, x-r, y, x-r/2, y+r, x+r/2, y+r, x+r, y);
            g.DrawEllipse(pen, x-r/3, y-r/3, 2*r/3, 2*r/3);
            if (!_password.UseSystemPasswordChar) g.DrawLine(pen, x-r, y-r, x+r, y+r);
        };
        void SetPasswordHidden(bool hidden)
        {
            _password.UseSystemPasswordChar = hidden;
            btnTogglePass.AccessibleName = hidden ? "Hiện mật khẩu" : "Ẩn mật khẩu";
            btnTogglePass.Invalidate();
        }
        btnTogglePass.Click += (_, _) => SetPasswordHidden(!_password.UseSystemPasswordChar);
        _authView.VisibleChanged += (_, _) => SetPasswordHidden(true);
        passRow.Controls.Add(_password, 0, 0);
        passRow.Controls.Add(btnTogglePass, 1, 0);

        var regFlow = new FlowLayoutPanel { FlowDirection = FlowDirection.TopDown, AutoSize = true, AutoSizeMode = AutoSizeMode.GrowAndShrink, WrapContents = false, Margin = new(0) };
        _registerFieldsPanel.AutoSizeMode = _serverConfigPanel.AutoSizeMode = AutoSizeMode.GrowAndShrink;
        var sendCode = new Button { Text = "Gửi mã", Width = 150, Height = 32, FlatStyle = FlatStyle.Flat,
            ForeColor = Color.White, BackColor = CardDark, Cursor = Cursors.Hand };
        var codeRow = new FlowLayoutPanel { AutoSize = true, WrapContents = false, Margin = new(0) };
        _registrationCode.Margin = new(3, 8, 3, 0);
        codeRow.Controls.AddRange([_registrationCode, sendCode]);
        var resendTimer = new System.Windows.Forms.Timer { Interval = 1000 };
        FormClosed += (_, _) => resendTimer.Dispose();
        void RefreshSendCode()
        {
            int seconds = Math.Max(0, (int)Math.Ceiling((_resendAt - DateTimeOffset.UtcNow).TotalSeconds));
            sendCode.Enabled = !_busy && seconds == 0;
            sendCode.BackColor = sendCode.Enabled ? CardDark : Color.FromArgb(195, 205, 183);
            sendCode.Text = seconds > 0 ? $"Gửi lại sau {seconds}s" : _registrationReceipt == null ? "Gửi mã" : "Gửi lại mã";
            resendTimer.Enabled = seconds > 0 || _busy;
        }
        resendTimer.Tick += (_, _) => RefreshSendCode();
        _email.TextChanged += (_, _) =>
        {
            _registrationReceipt = null;
            _registrationCode.Clear();
            _resendAt = default;
            _authStatus.Text = "";
            RefreshSendCode();
        };
        sendCode.Click += async (_, _) =>
        {
            await RunBusyAsync(async () =>
            {
                RefreshSendCode();
                await SendRegistrationCodeAsync();
            });
            RefreshSendCode();
        };
        regFlow.Controls.AddRange([
            FieldLabel("Xác nhận mật khẩu:"), _confirmPassword,
            FieldLabel("Email"), _email, FieldLabel("Mã xác nhận email"), codeRow
        ]);
        _registerFieldsPanel.Controls.Add(regFlow);

        _btnSubmitAuth.Width = 300;
        _btnSubmitAuth.Height = 42;
        _btnSubmitAuth.Font = new Font("Segoe UI", 11, FontStyle.Bold);

        _lnkSwitchAuthMode.Click += (_, _) =>
        {
            if (_busy) return;
            _isRegisterMode = !_isRegisterMode;
            SetPasswordHidden(true);
            _registerFieldsPanel.Visible = _isRegisterMode;
            _authHeader.Text = _isRegisterMode ? "TẠO TÀI KHOẢN" : "ĐĂNG NHẬP";
            _btnSubmitAuth.Text = _isRegisterMode ? "ĐĂNG KÝ TÀI KHOẢN" : "ĐĂNG NHẬP";
            _lnkSwitchAuthMode.Text = _isRegisterMode ? "Đã có tài khoản? Quay lại đăng nhập" : "Chưa có tài khoản? Tạo tài khoản mới";
            _authStatus.Text = "";
        };

        var extraLinks = new FlowLayoutPanel { AutoSize = true, Margin = new(0, 8, 0, 0) };
        var lnkReset = new LinkLabel { Text = "Quên mật khẩu?", AutoSize = true, LinkColor = Color.Silver, Margin = new(0, 0, 16, 0) };
        lnkReset.Click += async (_, _) => await RunBusyAsync(ResetAsync);
        var lnkCfg = new LinkLabel { Text = "Cài đặt kết nối", AutoSize = true, LinkColor = Color.Silver };
        lnkCfg.Click += (_, _) => _serverConfigPanel.Visible = !_serverConfigPanel.Visible;
        extraLinks.Controls.Add(lnkReset);
        if (allowServerSelection) extraLinks.Controls.Add(lnkCfg);

        var cfgFlow = new FlowLayoutPanel { FlowDirection = FlowDirection.TopDown, AutoSize = true, AutoSizeMode = AutoSizeMode.GrowAndShrink, WrapContents = false, Margin = new(0, 8, 0, 0) };
        var hpRow = new FlowLayoutPanel { AutoSize = true, AutoSizeMode = AutoSizeMode.GrowAndShrink, WrapContents = false };
        _host.AccessibleName = "Địa chỉ máy chủ";
        _port.AccessibleName = "Cổng kết nối";
        hpRow.Controls.AddRange([new Label { Text = "Máy chủ", ForeColor = Color.Silver, AutoSize = true, Padding = new(0, 4, 0, 0) }, _host, _port, _tls]);
        cfgFlow.Controls.AddRange([hpRow, _pin]);
        _serverConfigPanel.Controls.Add(cfgFlow);

        stack.Controls.AddRange([
            _authHeader,
            new Panel { Height = 12 },
            FieldLabel("Tên đăng nhập:"), _username,
            FieldLabel("Mật khẩu:"), passRow,
            _registerFieldsPanel,
            new Panel { Height = 16 },
            _btnSubmitAuth,
            new Panel { Height = 10 },
            _lnkSwitchAuthMode,
            extraLinks,
            _serverConfigPanel,
            new Panel { Height = 8 },
            _authStatus
        ]);

        rightWrapper.Controls.Add(card);
        void CenterCard()
        {
            rightWrapper.AutoScroll = card.Height > rightWrapper.Height;
            var offset = rightWrapper.AutoScrollPosition;
            card.Location = new(Math.Max(0, (rightWrapper.ClientSize.Width - card.Width) / 2) + offset.X,
                Math.Max(0, (rightWrapper.ClientSize.Height - card.Height) / 2) + offset.Y);
        }
        rightWrapper.Resize += (_, _) => CenterCard();
        card.SizeChanged += (_, _) => CenterCard();

        split.Controls.Add(artPanel, 0, 0);
        split.Controls.Add(rightWrapper, 1, 0);
        _authView.Controls.Add(split);
    }

    private void BuildLobbyView()
    {
        var layout = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 2, RowCount = 1, Margin = new(0) };
        layout.ColumnStyles.Add(new(SizeType.Absolute, 230));
        layout.ColumnStyles.Add(new(SizeType.Percent, 100));

        var sidebar = new Panel { Dock = DockStyle.Fill, BackColor = Color.FromArgb(30, 28, 26), Padding = new(12, 12, 10, 8) };
        var sideStack = new FlowLayoutPanel { FlowDirection = FlowDirection.TopDown, Dock = DockStyle.Fill, WrapContents = false, AutoScroll = true, Margin = new(0) };

        var logo = new Label { Text = "Sảnh chờ", Font = new Font("Segoe UI", 15, FontStyle.Bold), ForeColor = Color.White, AutoSize = true, Margin = new(0, 0, 0, 16) };
        var navPlay = NavButton("♞   Chơi với người", true);
        _practiceTab = NavButton("♟   Chơi với máy", false);
        navPlay.Click += (_, _) => { if (_mode.Enabled && PracticeSelected) _mode.SelectedIndex = 0; };
        _practiceTab.Click += (_, _) => { if (_mode.Enabled) _mode.SelectedIndex = 2; };
        _mode.SelectedIndexChanged += (_, _) =>
        {
            navPlay.BackColor = PracticeSelected ? Color.Transparent : SurfaceDark;
            _practiceTab.BackColor = PracticeSelected ? SurfaceDark : Color.Transparent;
            navPlay.ForeColor = PracticeSelected ? Color.Silver : Color.White;
            _practiceTab.ForeColor = PracticeSelected ? Color.White : Color.Silver;
        };

        var btnLogout = StyledButton("↪   Đăng xuất", DisconnectAsync, CardDark, Color.LightCoral);
        btnLogout.Width = 190;
        btnLogout.Margin = new(0, 6, 0, 0);

        var mine = NavButton("♙   Trang cá nhân", false);
        mine.Click += (_, _) => OpenProfile(_user?.Username);
        _friendsButton.Click += (_, _) => OpenFriends();
        var edit = StyledButton("Đổi ảnh đại diện", EditAvatarAsync, CardDark, Color.White);
        foreach (var button in new[] { edit, btnLogout }) { button.AutoSize = false; button.Size = new(186, 38); }
        _stats.Margin = new(6, 6, 6, 8);
        sideStack.Controls.AddRange([logo, navPlay, _practiceTab, mine, _friendsButton, _stats, edit, btnLogout]);
        sidebar.Controls.Add(sideStack);

        var mainArea = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 1, RowCount = 3, Padding = new(18) };
        mainArea.RowStyles.Add(new(SizeType.AutoSize));
        mainArea.RowStyles.Add(new(SizeType.AutoSize));
        mainArea.RowStyles.Add(new(SizeType.Percent, 100));

        var heroCard = new TableLayoutPanel { Dock = DockStyle.Fill, AutoSize = true, ColumnCount = 3, RowCount = 1,
            BackColor = SurfaceDark, Padding = new(18), Margin = new(0, 0, 0, 14) };
        heroCard.ColumnStyles.Add(new(SizeType.AutoSize));
        heroCard.ColumnStyles.Add(new(SizeType.Percent, 100));
        heroCard.ColumnStyles.Add(new(SizeType.AutoSize));
        var profile = new FlowLayoutPanel { Dock = DockStyle.Fill, AutoSize = true, FlowDirection = FlowDirection.TopDown, WrapContents = false };
        var modeDesc = new Label { Text = "10 phút mỗi bên   •   Không cộng giây", ForeColor = Color.Silver, AutoSize = true, Margin = new(3, 5, 0, 0) };
        _mode.SelectedIndexChanged += (_, _) => modeDesc.Text = PracticeSelected ? "10 phút mỗi bên   •   Không tính điểm Elo" : "10 phút mỗi bên   •   Không cộng giây";
        profile.Resize += (_, _) =>
        {
            foreach (var field in new[] { _lobbyGreeting, _lobbyConnStatus, modeDesc }) field.MaximumSize = new(Math.Max(1, profile.Width - field.Margin.Horizontal), 0);
        };

        _btnFindOpponent.Width = 206;
        _btnFindOpponent.Height = 48;
        _btnFindOpponent.Font = new Font("Segoe UI", 12, FontStyle.Bold);
        _btnCancelFind.Width = 206;
        _btnCancelFind.Height = 48;
        _btnCancelFind.Font = new Font("Segoe UI", 12, FontStyle.Bold);

        profile.Controls.AddRange([_lobbyGreeting, _lobbyConnStatus, modeDesc]);
        var play = new FlowLayoutPanel { AutoSize = true, AutoSizeMode = AutoSizeMode.GrowAndShrink, Anchor = AnchorStyles.None, WrapContents = false, FlowDirection = FlowDirection.TopDown };
        _btnFindOpponent.AutoSizeMode = _btnCancelFind.AutoSizeMode = AutoSizeMode.GrowAndShrink;
        _btnFindOpponent.MinimumSize = _btnCancelFind.MinimumSize = new(185, 42);
        play.Controls.AddRange([_mode, _btnFindOpponent, _btnCancelFind]);
        heroCard.Controls.Add(_myAvatar, 0, 0);
        heroCard.Controls.Add(profile, 1, 0);
        heroCard.Controls.Add(play, 2, 0);

        var bottomGrid = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 2, RowCount = 1 };
        bottomGrid.ColumnStyles.Add(new(SizeType.Percent, 45));
        bottomGrid.ColumnStyles.Add(new(SizeType.Percent, 55));

        var guideCard = new Panel { Dock = DockStyle.Fill, BackColor = SurfaceDark, Padding = new(18), Margin = new(0, 0, 12, 0) };
        guideCard.Controls.Add(new Label
        {
            Dock = DockStyle.Fill,
            ForeColor = Color.Gainsboro,
            Text = "📋 BẮT ĐẦU VÁN CỜ\n\n"
                 + "Chỉ ván Xếp hạng mới tính điểm Elo. Để đấu riêng, vào Bạn bè → Mời chơi hoặc tạo phòng và gửi mã. Cả hai bấm Sẵn sàng để bắt đầu.\n\n"
                 + "Để luyện tập, chọn Chơi với máy, chọn màu quân và độ khó rồi bấm Bắt đầu. Bạn có thể xin gợi ý và đi lại."
        });

        var rulesCard = new Label
        {
            Dock = DockStyle.Fill, BackColor = SurfaceDark, Padding = new(18), ForeColor = Color.Gainsboro,
            Text = "♟ TRONG VÁN CỜ\n\n"
                 + "Nhập thành bằng cách di chuyển vua hai ô về phía xe.\n\n"
                 + "Khi tốt đến hàng cuối, chọn quân muốn phong cấp.\n\n"
                 + "Chấm là ô có thể đi, vòng tròn là quân có thể bắt. Đặt trước nhiều nước khi đối thủ đang đi. Nhấn Esc để hủy cả chuỗi.\n\n"
                 + "Nhấp phải để đánh dấu ô, kéo chuột phải để vẽ mũi tên. Nhấp trái để xóa."
        };

        bottomGrid.Controls.Add(guideCard, 0, 0);
        bottomGrid.Controls.Add(rulesCard, 1, 0);

        mainArea.Controls.Add(heroCard, 0, 0);
        mainArea.Controls.Add(PrivateRoomBar(), 0, 1);
        mainArea.Controls.Add(BuildLobbyTabs(bottomGrid), 0, 2);

        layout.Controls.Add(sidebar, 0, 0);
        layout.Controls.Add(mainArea, 1, 0);
        _lobbyView.Controls.Add(layout);
    }

    private void BuildReadyOverlay()
    {
        _readyOverlay.Controls.Clear();
        _readyOverlay.Paint += (_, e) =>
        {
            using var pen = new Pen(AccentGreen, 2);
            e.Graphics.DrawRectangle(pen, 1, 1, _readyOverlay.Width - 2, _readyOverlay.Height - 2);
        };

        var layout = new TableLayoutPanel
        {
            AutoSize = true,
            AutoSizeMode = AutoSizeMode.GrowAndShrink,
            ColumnCount = 1,
            RowCount = 6,
            BackColor = Color.FromArgb(42, 40, 37),
            Margin = new(0),
            Padding = new(0, 0, 0, 14)
        };
        layout.ColumnStyles.Add(new(SizeType.Percent, 100));
        layout.RowStyles.Add(new(SizeType.Absolute, 8));

        var topBar = new Panel { Dock = DockStyle.Fill, BackColor = AccentGreen, Margin = new(0) };

        _btnOverlayReady.Dock = DockStyle.Fill;
        _btnOverlayReady.AutoSize = false;
        _btnOverlayReady.Padding = new(4);
        _btnOverlayReady.Margin = new(28, 6, 28, 6);
        _btnOverlayReady.Font = new Font("Segoe UI", 10.5f, FontStyle.Bold);

        _btnOverlayLeave.Dock = DockStyle.Fill;
        _btnOverlayLeave.AutoSize = false;
        _btnOverlayLeave.Padding = new(4);
        _btnOverlayLeave.Margin = new(28, 4, 28, 6);

        layout.Controls.Add(topBar, 0, 0);
        layout.Controls.Add(_readyTitleLabel, 0, 1);
        layout.Controls.Add(_readyCountdownLabel, 0, 2);
        layout.Controls.Add(_readyStatusLabel, 0, 3);
        layout.Controls.Add(_btnOverlayReady, 0, 4);
        layout.Controls.Add(_btnOverlayLeave, 0, 5);
        for (int row = 1; row <= 3; row++) layout.RowStyles.Add(new(SizeType.AutoSize));
        layout.RowStyles.Add(new(SizeType.Absolute, 56));
        layout.RowStyles.Add(new(SizeType.Absolute, 50));

        _readyOverlay.Controls.Add(layout);
    }

    private void BuildResultOverlay()
    {
        _resultOverlay.Controls.Clear();
        _resultOverlay.Paint += (_, e) =>
        {
            using var pen = new Pen(Color.FromArgb(95, 90, 84), 2);
            e.Graphics.DrawRectangle(pen, 1, 1, _resultOverlay.Width - 2, _resultOverlay.Height - 2);
        };

        var layout = new TableLayoutPanel
        {
            AutoSize = true,
            AutoSizeMode = AutoSizeMode.GrowAndShrink,
            ColumnCount = 1,
            RowCount = 6,
            BackColor = Color.FromArgb(42, 40, 37),
            Margin = new(0),
            Padding = new(0, 0, 0, 14)
        };
        layout.ColumnStyles.Add(new(SizeType.Percent, 100));
        layout.RowStyles.Add(new(SizeType.Absolute, 8));

        var btnNewMatch = _newGame = StyledButton("⚔ Tìm ván mới", async () =>
        {
            if (_match?.Mode == "private") _mode.SelectedIndex = 1;
            _resultOverlay.Visible = false;
            await ReturnToLobbyAsync();
            await FindMatchAsync();
        }, AccentGreen, Color.White);
        btnNewMatch.Dock = DockStyle.Fill;
        btnNewMatch.AutoSize = false;
        btnNewMatch.Padding = new(4);
        btnNewMatch.Margin = new(28, 4, 28, 6);
        btnNewMatch.Font = new Font("Segoe UI", 10.5f, FontStyle.Bold);

        var bottomRow = new TableLayoutPanel
        {
            Dock = DockStyle.Fill,
            AutoSize = false,
            ColumnCount = 2,
            RowCount = 1,
            Margin = new(28, 4, 28, 6)
        };
        bottomRow.ColumnStyles.Add(new(SizeType.Percent, 50));
        bottomRow.ColumnStyles.Add(new(SizeType.Percent, 50));

        var btnReviewBoard = StyledButton("Xem bàn cờ", () => { _resultOverlay.Visible = false; }, CardDark, Color.Gainsboro);
        btnReviewBoard.Dock = DockStyle.Fill;
        btnReviewBoard.AutoSize = false;
        btnReviewBoard.Padding = new(4);
        btnReviewBoard.Margin = new(0, 0, 5, 0);

        var btnLobby = StyledButton("⬅ Sảnh chờ", async () =>
        {
            _resultOverlay.Visible = false;
            await ReturnToLobbyAsync();
        }, Color.FromArgb(30, 120, 190), Color.White);
        btnLobby.Dock = DockStyle.Fill;
        btnLobby.AutoSize = false;
        btnLobby.Padding = new(4);
        btnLobby.Margin = new(5, 0, 0, 0);

        bottomRow.Controls.Add(btnReviewBoard, 0, 0);
        bottomRow.Controls.Add(btnLobby, 1, 0);

        layout.Controls.Add(_resultAccentBar, 0, 0);
        layout.Controls.Add(_resultIconLabel, 0, 1);
        layout.Controls.Add(_resultTitleLabel, 0, 2);
        layout.Controls.Add(_resultReasonLabel, 0, 3);
        _reviewButton = StyledButton("Phân tích ván cờ", ReviewCurrentAsync, CardDark, Color.White);
        _rematchButton = StyledButton("Tái đấu", RematchAsync, CardDark, Color.White);
        var options = new FlowLayoutPanel { AutoSize = true, AutoSizeMode = AutoSizeMode.GrowAndShrink, Anchor = AnchorStyles.None, WrapContents = false };
        _reviewButton.AutoSizeMode = _rematchButton.AutoSizeMode = AutoSizeMode.GrowAndShrink;
        options.Controls.AddRange([_reviewButton, _rematchButton]);
        layout.RowCount = 7;
        layout.Controls.Add(options, 0, 4);
        layout.Controls.Add(btnNewMatch, 0, 5);
        layout.Controls.Add(bottomRow, 0, 6);
        for (int row = 1; row <= 4; row++) layout.RowStyles.Add(new(SizeType.AutoSize));
        layout.RowStyles.Add(new(SizeType.Absolute, 54));
        layout.RowStyles.Add(new(SizeType.Absolute, 50));

        _resultOverlay.Controls.Add(layout);
    }

    private static void CenterOverlay(Control overlay)
    {
        if (overlay.Parent is null) return;
        overlay.Location = new(
            Math.Max(0, (overlay.Parent.Width - overlay.Width) / 2),
            Math.Max(0, (overlay.Parent.Height - overlay.Height) / 2)
        );
    }

    private void BuildGameView()
    {
        var root = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 2, RowCount = 1, Padding = new(16) };
        root.ColumnStyles.Add(new(SizeType.Percent, 62));
        root.ColumnStyles.Add(new(SizeType.Percent, 38));

        var leftColumn = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 1, RowCount = 3, Margin = new(0) };
        leftColumn.RowStyles.Add(new(SizeType.AutoSize));
        leftColumn.RowStyles.Add(new(SizeType.Percent, 100));
        leftColumn.RowStyles.Add(new(SizeType.AutoSize));

        var topHud = CreateHudBar(_topPlayerName, _topClockLabel, _topAvatar);
        var bottomHud = CreateHudBar(_bottomPlayerName, _bottomClockLabel, _bottomAvatar);

        var boardFrame = new Panel { Dock = DockStyle.Fill, Padding = new(6), BackColor = SurfaceDark, Margin = new(0, 6, 0, 6) };
        BuildBoardGrid();
        BuildReadyOverlay();
        BuildResultOverlay();
        boardFrame.Controls.Add(_readyOverlay);
        boardFrame.Controls.Add(_resultOverlay);
        void LayoutBoard()
        {
            var area = boardFrame.DisplayRectangle;
            if (area.Width <= 0 || area.Height <= 0) return;
            int label = (int)_board.ColumnStyles[0].Width;
            int size = Math.Max(8, (Math.Min(area.Width, area.Height) - label) / 8 * 8) + label;
            _board.SetBounds(area.Left + (area.Width - size) / 2, area.Top + (area.Height - size) / 2, size, size);
            foreach (var overlay in new[] { _readyOverlay, _resultOverlay })
            {
                overlay.AutoSize = false;
                overlay.MinimumSize = Size.Empty;
                var content = (TableLayoutPanel)overlay.Controls[0];
                int width = Math.Min(area.Width, LogicalToDeviceUnits(440));
                content.AutoSize = false;
                overlay.AutoScroll = false;
                content.Location = new(overlay.Padding.Left, overlay.Padding.Top);
                content.Width = width - overlay.Padding.Horizontal;
                content.Height = 1;
                content.PerformLayout();
                int height = content.GetRowHeights().Sum() + content.Padding.Vertical;
                if (height + overlay.Padding.Vertical > area.Height)
                    content.Width -= SystemInformation.VerticalScrollBarWidth;
                content.Height = height;
                overlay.Size = new(width, Math.Min(area.Height, height + overlay.Padding.Vertical));
                overlay.AutoScroll = height + overlay.Padding.Vertical > area.Height;
            }
            CenterOverlay(_readyOverlay);
            CenterOverlay(_resultOverlay);
        }
        boardFrame.Resize += (_, _) => LayoutBoard();
        _readyOverlay.VisibleChanged += (_, _) => { if (_readyOverlay.Visible) LayoutBoard(); };
        _resultOverlay.VisibleChanged += (_, _) => { if (_resultOverlay.Visible) LayoutBoard(); };
        _board.Dock = DockStyle.None;
        boardFrame.Controls.Add(_board);
        _readyOverlay.BringToFront();
        _resultOverlay.BringToFront();

        leftColumn.Controls.Add(topHud, 0, 0);
        leftColumn.Controls.Add(boardFrame, 0, 1);
        leftColumn.Controls.Add(bottomHud, 0, 2);

        var rightColumn = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 1, RowCount = 5, Padding = new(16, 0, 0, 0) };
        rightColumn.RowStyles.Add(new(SizeType.AutoSize));
        rightColumn.RowStyles.Add(new(SizeType.AutoSize));
        rightColumn.RowStyles.Add(new(SizeType.Percent, 42));
        rightColumn.RowStyles.Add(new(SizeType.Percent, 58));
        rightColumn.RowStyles.Add(new(SizeType.AutoSize));

        var statusBox = new FlowLayoutPanel { FlowDirection = FlowDirection.TopDown, AutoSize = true, Dock = DockStyle.Fill, BackColor = SurfaceDark, Padding = new(12) };
        statusBox.Controls.AddRange([_matchStatusBanner, _material, _captured, _planned, _networkStatus]);
        statusBox.Resize += (_, _) => _captured.MaximumSize = new(Math.Max(1, statusBox.DisplayRectangle.Width - _captured.Margin.Horizontal), 0);

        var actionBar = new FlowLayoutPanel { AutoSize = true, Dock = DockStyle.Fill, Margin = new(0, 8, 0, 8) };
        _draw = StyledButton("Xin hòa", () => MatchCommandAsync(_match?.DrawOfferedBy == null ? "OfferDraw" : "AcceptDraw"), CardDark, Color.White);
        _decline = StyledButton("Từ chối", () => MatchCommandAsync("DeclineDraw"), CardDark, Color.White);
        _reviewAgain = StyledButton("Xem lại ván", ReviewCurrentAsync, CardDark, Color.White);
        _hint = StyledButton("Gợi ý", HintAsync, AccentGreen, Color.White);
        _undo = StyledButton("Đi lại", UndoAsync, CardDark, Color.White);
        actionBar.Controls.AddRange([_draw, _decline, _hint, _undo, _btnSync, _btnResign, _btnBackLobby, _reviewAgain]);
        foreach (Button action in actionBar.Controls)
        {
            action.AutoSizeMode = AutoSizeMode.GrowAndShrink;
            action.Padding = new(8, 4, 8, 4);
        }
        _btnResign.Text = "Đầu hàng";

        var movePanel = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 1, RowCount = 2, BackColor = SurfaceDark, Padding = new(10), Margin = new(0, 0, 0, 8) };
        movePanel.ColumnStyles.Add(new(SizeType.Percent, 100));
        movePanel.RowStyles.Add(new(SizeType.AutoSize));
        movePanel.RowStyles.Add(new(SizeType.Percent, 100));
        movePanel.Controls.Add(new Label { Text = "📜 CÁC NƯỚC ĐÃ ĐI", Font = new Font("Segoe UI", 9.5f, FontStyle.Bold), ForeColor = Color.White, AutoSize = true, Margin = new(0, 0, 0, 6) }, 0, 0);
        movePanel.Controls.Add(_moveList, 0, 1);

        var chatPanel = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 1, RowCount = 2, BackColor = SurfaceDark, Padding = new(10) };
        chatPanel.ColumnStyles.Add(new(SizeType.Percent, 100));
        chatPanel.RowStyles.Add(new(SizeType.AutoSize));
        chatPanel.RowStyles.Add(new(SizeType.Percent, 100));
        chatPanel.Controls.Add(_messageTitle, 0, 0);
        chatPanel.Controls.Add(_messages, 0, 1);

        var chatInputBar = new TableLayoutPanel { Dock = DockStyle.Fill, AutoSize = true, ColumnCount = 2, RowCount = 1, Margin = new(0, 6, 0, 0) };
        chatInputBar.ColumnStyles.Add(new(SizeType.Percent, 100));
        chatInputBar.ColumnStyles.Add(new(SizeType.AutoSize));
        chatInputBar.Controls.Add(_chat, 0, 0);
        chatInputBar.Controls.Add(_btnSend, 1, 0);

        _chat.KeyDown += async (_, e) =>
        {
            if (e.KeyCode == Keys.Enter)
            {
                e.SuppressKeyPress = true;
                await RunBusyAsync(SendChatAsync);
            }
        };

        rightColumn.Controls.Add(statusBox, 0, 0);
        rightColumn.Controls.Add(actionBar, 0, 1);
        rightColumn.Controls.Add(movePanel, 0, 2);
        rightColumn.Controls.Add(chatPanel, 0, 3);
        rightColumn.Controls.Add(chatInputBar, 0, 4);

        root.Controls.Add(leftColumn, 0, 0);
        root.Controls.Add(rightColumn, 1, 0);
        _gameView.Controls.Add(root);
    }

    private static TableLayoutPanel CreateHudBar(Label nameLabel, Label clockLabel, Control avatar)
    {
        var bar = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 3, RowCount = 1, AutoSize = true, BackColor = SurfaceDark, Padding = new(10, 4, 10, 4) };
        bar.ColumnStyles.Add(new(SizeType.AutoSize));
        bar.ColumnStyles.Add(new(SizeType.Percent, 100));
        bar.ColumnStyles.Add(new(SizeType.AutoSize));
        nameLabel.Anchor = clockLabel.Anchor = AnchorStyles.Left;
        bar.Controls.Add(avatar, 0, 0);
        bar.Controls.Add(nameLabel, 1, 0);
        bar.Controls.Add(clockLabel, 2, 0);
        return bar;
    }

    private bool IsAmIWhite(MatchState state) =>
        _user?.Id == state.White.UserId ||
        (!string.IsNullOrEmpty(_user?.Username) &&
         string.Equals(_user.Username, state.White.Username, StringComparison.OrdinalIgnoreCase));

    private int ScreenToBoardIndex(int screenIdx)
    {
        int screenRow = screenIdx / 8;
        int screenCol = screenIdx % 8;
        int rank = _isFlipped ? screenRow : (7 - screenRow);
        int file = _isFlipped ? (7 - screenCol) : screenCol;
        return rank * 8 + file;
    }

    private void BuildBoardGrid()
    {
        _board.Controls.Clear();
        _board.ColumnStyles.Clear();
        _board.RowStyles.Clear();

        _board.ColumnStyles.Add(new(SizeType.Absolute, 24));
        for (int i = 0; i < 8; i++) _board.ColumnStyles.Add(new(SizeType.Percent, 12.5f));
        for (int i = 0; i < 8; i++) _board.RowStyles.Add(new(SizeType.Percent, 12.5f));
        _board.RowStyles.Add(new(SizeType.Absolute, 24));

        for (int r = 0; r < 8; r++)
        {
            _rankLabels[r] = new Label { Text = (8 - r).ToString(), Dock = DockStyle.Fill, TextAlign = ContentAlignment.MiddleCenter, ForeColor = Color.Silver, Font = new Font("Segoe UI", 9, FontStyle.Bold) };
            _board.Controls.Add(_rankLabels[r], 0, r);
        }

        for (int f = 0; f < 8; f++)
        {
            _fileLabels[f] = new Label { Text = ((char)('a' + f)).ToString(), Dock = DockStyle.Fill, TextAlign = ContentAlignment.MiddleCenter, ForeColor = Color.Silver, Font = new Font("Segoe UI", 9, FontStyle.Bold) };
            _board.Controls.Add(_fileLabels[f], f + 1, 8);
        }

        for (int screenIdx = 0; screenIdx < 64; screenIdx++)
        {
            int capturedScreenIdx = screenIdx;
            int row = screenIdx / 8;
            int col = screenIdx % 8;
            var btn = new Button
            {
                Dock = DockStyle.Fill,
                Margin = new(0),
                FlatStyle = FlatStyle.Flat,
                Text = "",
                Name = "cell_" + screenIdx
            };
            btn.FlatAppearance.BorderSize = 0;
            btn.Paint += (_, e) =>
            {
                int index = ScreenToBoardIndex(capturedScreenIdx);
                DrawSquarePiece(e.Graphics, btn, capturedScreenIdx);
                if (_settings.LegalMoves && _targets.Contains(index))
                    DrawMarker(e.Graphics, btn, index, Color.FromArgb(78, 20, 26, 18));
                else if (_premoves.IsDestination(index))
                    DrawMarker(e.Graphics, btn, index, Color.FromArgb(180, 35, 99, 196));
                DrawNotes(e.Graphics, btn, index);
            };
            btn.MouseDown += (_, e) => { if (e.Button == MouseButtons.Right) btn.Capture = true; };
            btn.MouseUp += async (_, e) =>
            {
                if (e.Button == MouseButtons.Right) btn.Capture = false;
                if (e.Button == MouseButtons.Left && btn.ClientRectangle.Contains(e.Location)) return;
                var target = _board.GetChildAtPoint(_board.PointToClient(btn.PointToScreen(e.Location))) as Button;
                if (target == null || _match?.Status != "active") return;
                if (e.Button == MouseButtons.Right)
                {
                    ToggleNote(ScreenToBoardIndex(capturedScreenIdx), ScreenToBoardIndex(Array.IndexOf(_squares, target)));
                    return;
                }
                if (e.Button != MouseButtons.Left) return;
                _selectedIndex = null;
                await OnSquareClickedAsync(capturedScreenIdx);
                if (_selectedIndex != null) await OnSquareClickedAsync(Array.IndexOf(_squares, target));
            };
            btn.Click += async (_, _) => await OnSquareClickedAsync(capturedScreenIdx);
            _squares[screenIdx] = btn;
            _board.Controls.Add(btn, col + 1, row);
        }
        RefreshSquareColors();
    }

    private static void DrawPiece(Graphics g, RectangleF rect, char piece)
    {

        const string pieces = "KQRBNPkqrbnp";
        const string symbols = "♚♛♜♝♞♟♚♛♜♝♞♟";
        int index = pieces.IndexOf(piece);
        if (index < 0) return;

        bool isWhitePiece = index < 6;
        string symbol = symbols[index].ToString();

        g.SmoothingMode = SmoothingMode.AntiAlias;
        g.TextRenderingHint = System.Drawing.Text.TextRenderingHint.AntiAlias;

        float fontSize = Math.Max(12f, rect.Height * 0.71f);
        using var font = new Font("Segoe UI Symbol", fontSize, FontStyle.Bold, GraphicsUnit.Pixel);
        using var sf = new StringFormat { Alignment = StringAlignment.Center, LineAlignment = StringAlignment.Center };

        Color outlineColor = isWhitePiece ? Color.FromArgb(35, 35, 35) : Color.FromArgb(120, 255, 255, 255);
        Color fillColor = isWhitePiece ? Color.FromArgb(250, 248, 242) : Color.FromArgb(24, 24, 24);

        using var outlineBrush = new SolidBrush(outlineColor);
        using var fillBrush = new SolidBrush(fillColor);

        float d = isWhitePiece ? 1.5f : 1.0f;
        g.DrawString(symbol, font, outlineBrush, new RectangleF(rect.X - d, rect.Y, rect.Width, rect.Height), sf);
        g.DrawString(symbol, font, outlineBrush, new RectangleF(rect.X + d, rect.Y, rect.Width, rect.Height), sf);
        g.DrawString(symbol, font, outlineBrush, new RectangleF(rect.X, rect.Y - d, rect.Width, rect.Height), sf);
        g.DrawString(symbol, font, outlineBrush, new RectangleF(rect.X, rect.Y + d, rect.Width, rect.Height), sf);
        g.DrawString(symbol, font, fillBrush, rect, sf);
    }

    private async Task OnSquareClickedAsync(int screenIdx)
    {
        if (_match?.Status != "active" || _busy || _currentBoard.Length != 64) return;
        int boardIdx = ScreenToBoardIndex(screenIdx);
        bool amIWhite = IsAmIWhite(_match);
        ClearNotes();
        bool planning = amIWhite != (_match.SideToMove == "white");
        char clickedPiece = DisplayBoard[boardIdx];

        if (_selectedIndex == boardIdx)
        {
            _selectedIndex = null;
            RefreshSquareColors();
            return;
        }

        if (amIWhite ? char.IsUpper(clickedPiece) : char.IsLower(clickedPiece))
        {
            _selectedIndex = boardIdx;
            RefreshSquareColors();
            return;
        }

        if (_selectedIndex is not int from || !_targets.Contains(boardIdx)) return;
        string fromSq = IndexToAlgebraic(from);
        string toSq = IndexToAlgebraic(boardIdx);
        var current = _match;
        string? promotion = null;
        if (DisplayBoard[from] == (amIWhite ? 'P' : 'p') && boardIdx / 8 == (amIWhite ? 7 : 0))
        {
            promotion = _settings.AutoQueen ? "q" : ChoosePromotion();
            if (promotion == null || current != _match) return;
        }
        _selectedIndex = null;
        if (planning)
        {
            _premoves.Enqueue(new(from, boardIdx, promotion));
            RefreshPlanLabel();
        }
        RefreshSquareColors();
        if (!planning) await SendMoveAsync(new(current.MatchId, current.Version, fromSq, toSq, promotion));
    }

    private static string IndexToAlgebraic(int boardIdx) => $"{(char)('a' + (boardIdx % 8))}{(boardIdx / 8) + 1}";

    private void RefreshSquareColors()
    {
        _targets.Clear();
        if (_selectedIndex is int src && _match is { Status: "active" } state)
        {
            bool white = IsAmIWhite(state);
            if (white != (state.SideToMove == "white"))
            {
                if (_premoves.Board != null || _premoves.Rebuild(state.Board, white, state.CastlingRights))
                    _targets.UnionWith(_premoves.Targets(src));
                else RefreshPlanLabel();
            }
            else
            {
                string from = IndexToAlgebraic(src);
                foreach (string move in state.LegalMoves.Split(' '))
                    if (move.Length == 4 && move.StartsWith(from, StringComparison.Ordinal))
                        _targets.Add((move[3] - '1') * 8 + move[2] - 'a');
            }
        }
        for (int screenIdx = 0; screenIdx < 64; screenIdx++)
        {
            int boardIdx = ScreenToBoardIndex(screenIdx);
            int rank = boardIdx / 8;
            int file = boardIdx % 8;

            _squares[screenIdx].AccessibleName = IndexToAlgebraic(boardIdx);
            if (_match?.InCheck == true && _currentBoard[boardIdx] == (_match.SideToMove == "white" ? 'K' : 'k'))
                _squares[screenIdx].BackColor = Color.IndianRed;
            else if (_selectedIndex == boardIdx)
                _squares[screenIdx].BackColor = SquareSelected;
            else if (_lastFromIndex == boardIdx || _lastToIndex == boardIdx)
                _squares[screenIdx].BackColor = SquareLastMove;
            else
                _squares[screenIdx].BackColor = (file + rank) % 2 == 0 ? Palette.Dark : Palette.Light;
            _squares[screenIdx].Invalidate();
        }
    }

    private void FlipBoardIfNeeded(bool flip)
    {
        if (_isFlipped == flip) return;
        _isFlipped = flip;

        for (int r = 0; r < 8; r++) _rankLabels[r].Text = flip ? (r + 1).ToString() : (8 - r).ToString();
        for (int f = 0; f < 8; f++) _fileLabels[f].Text = flip ? ((char)('h' - f)).ToString() : ((char)('a' + f)).ToString();
        RefreshSquareColors();
    }

    private async Task EnsureConnectedAsync()
    {
        var endpoint = new Endpoint(_host.Text.Trim(), (int)_port.Value, _tls.Checked, _pin.Text.Trim());
        if (_connection?.IsConnected == true && _endpoint == endpoint) return;
        var previous = _connection;
        _connection = null;
        if (previous != null) await previous.DisposeAsync();
        _authStatus.ForeColor = Color.Silver;
        _authStatus.Text = "Đang kết nối tới máy chủ...";
        _endpoint = endpoint;
        _connection = await OpenConnectionAsync(CancellationToken.None);
        _connection.Start();
    }

    private async Task SendRegistrationCodeAsync()
    {
        string email = _email.Text.Trim();
        await EnsureConnectedAsync();
        var reply = await RequestAsync("RequestRegistrationCode", new RegistrationCodeRequest(email));
        if (email != _email.Text.Trim()) return;
        _authStatus.ForeColor = reply.Ok == true ? AccentGreen : Color.Coral;
        if (reply.Ok != true)
        {
            _authStatus.Text = reply.Message ?? "Không thể gửi mã xác nhận.";
            return;
        }
        _registrationReceipt = reply.Read<RegistrationCodeReceipt>();
        _resendAt = DateTimeOffset.UtcNow.AddSeconds(_registrationReceipt.ResendAfterSeconds);
        _registrationCode.Clear();
        _registrationCode.Focus();
        string source = _registrationReceipt.LocalPickup ? "Mở tệp .eml trong thư mục mail của máy chủ demo."
            : "Hãy kiểm tra hộp thư và thư rác.";
        _authStatus.Text = $"{source} Mã có hiệu lực {_registrationReceipt.ExpiresInSeconds / 60} phút.";
    }

    private async Task SubmitAuthAsync()
    {
        await EnsureConnectedAsync();
        if (_isRegisterMode)
        {
            if (_password.Text != _confirmPassword.Text)
            {
                _authStatus.ForeColor = Color.Coral;
                _authStatus.Text = "Mật khẩu xác nhận không khớp.";
                return;
            }
            string code = _registrationCode.Text.Trim();
            if (_registrationReceipt == null || code.Length != 6 || !code.All(char.IsAsciiDigit))
            {
                _authStatus.ForeColor = Color.Coral;
                _authStatus.Text = _registrationReceipt == null ? "Bấm Gửi mã để xác nhận email." : "Nhập mã gồm 6 chữ số trong email.";
                return;
            }
            var reply = await RequestAsync("Register", new RegisterRequest(_username.Text, _email.Text, _password.Text,
                _registrationReceipt.VerificationId, code));
            _authStatus.ForeColor = reply.Ok == true ? AccentGreen : Color.Coral;
            if (reply.Ok == true)
            {
                _email.Clear();
                _confirmPassword.Clear();
                _authStatus.Text = "Đã xác nhận email và tạo tài khoản. Hãy chuyển sang Đăng nhập.";
            }
            else _authStatus.Text = reply.Message ?? "Đăng ký thất bại.";
        }
        else
        {
            Packet packet = await RequestAsync("Login", new LoginRequest(_username.Text, _password.Text));
            if (packet.Ok == true)
            {
                _user = packet.Read<UserInfo>();
                LoadPreferences();
                _ = CheckPingAsync();
                _password.Clear();
                _confirmPassword.Clear();
                _authStatus.Text = "";
                _lobbyGreeting.Text = $"Xin chào, {_user.Username}!";
                _lobbyConnStatus.Text = "● Đã kết nối";
                SetWaiting(false);
                _lobbyMessages.Clear();
                SwitchView(_lobbyView);
                await LoadLobbyAsync();
                RefreshSocial();
            }
            else
            {
                _authStatus.ForeColor = Color.Coral;
                _authStatus.Text = packet.Message ?? "Sai tài khoản hoặc mật khẩu.";
            }
        }
    }

    private async Task ResetAsync()
    {
        await EnsureConnectedAsync();
        if (_connection is null) return;
        using var dialog = new PasswordResetForm(_connection, _email.Text);
        dialog.ShowDialog(this);
    }

    private async Task FindMatchAsync()
    {
        if (PracticeSelected) { await StartPracticeAsync(); return; }
        string mode = _mode.SelectedIndex == 1 ? "casual" : "ranked";
        var reply = await RequestAsync("FindMatch", new FindMatchRequest(mode));
        if (reply.Ok == true && reply.Data.GetProperty("queued").GetBoolean() && _match is null)
        {
            _lobbyConnStatus.ForeColor = AccentGreen;
            _lobbyConnStatus.Text = mode == "ranked" ? "Đang tìm đối thủ có điểm Elo gần bạn..." : "Đang tìm đối thủ • Không tính điểm Elo";
            SetWaiting(true);
        }
        else if (reply.Ok != true)
        {
            _lobbyConnStatus.ForeColor = Color.Coral;
            _lobbyConnStatus.Text = $"⚠ {reply.Message ?? "Không thể tìm trận lúc này."}";
        }
    }

    private async Task CancelMatchAsync()
    {
        var reply = await RequestAsync("CancelMatch", new { });
        if (reply.Ok != true || _match != null) return;
        _lobbyConnStatus.ForeColor = AccentGreen;
        _lobbyConnStatus.Text = "● Đã kết nối";
        SetWaiting(false);
    }

    private async Task MatchCommandAsync(string type)
    {
        if (_match is null) return;
        var reply = await RequestAsync(type, new MatchRequest(_match.MatchId));
        if (reply.Ok == true) ApplyState(reply.Read<MatchState>(), trackMove: true);
    }

    private void RefreshActions()
    {
        bool inRoom = _match?.Status is "awaitingReady" or "active";
        _board.Enabled = !_busy && _match?.Status == "active";
        _draw.Enabled = !_busy && _match?.DrawOfferedBy != _user?.Id;
        _chat.Enabled = _btnSend.Enabled = !_busy && inRoom && _match?.Mode != "practice";
        if (_match is { Mode: "practice", Status: "active" } practice)
        {
            bool white = IsAmIWhite(practice);
            _hint.Enabled = !_busy && white == (practice.SideToMove == "white");
            _undo.Enabled = !_busy && practice.Ply > (white ? 0 : 1);
        }
        bool locked = _busy || _isReady || _match?.Status != "awaitingReady" || _readySecondsLeft <= 0;

        Color bg = locked ? Color.FromArgb(70, 68, 64) : AccentGreen;
        Color fg = locked ? Color.DarkGray : Color.White;

        _btnOverlayReady.Enabled = !locked;
        _btnOverlayReady.BackColor = bg;
        _btnOverlayReady.ForeColor = fg;
        _btnOverlayReady.Text = _isReady ? "✔ ĐÃ SẴN SÀNG (ĐỢI ĐỐI THỦ)" : "✔ SẴN SÀNG";
    }

    private void OnReadyTick(object? sender, EventArgs e)
    {
        if (_match?.Status != "awaitingReady")
        {
            _readyTimer.Stop();
            _readyOverlay.Visible = false;
            return;
        }

        _readySecondsLeft = Math.Max(0, (int)Math.Ceiling((_match.ReadyDeadline - DateTimeOffset.UtcNow).TotalSeconds));
        if (_readySecondsLeft > 0)
        {
            _readyCountdownLabel.Text = $"{_readySecondsLeft} giây";
            if (_readySecondsLeft <= 5) _readyCountdownLabel.ForeColor = Color.Coral;
        }
        else
        {
            _readyTimer.Stop();
            _readyCountdownLabel.Text = "0 giây";
            _readyCountdownLabel.ForeColor = Color.Coral;
            _readyStatusLabel.Text = "Hết thời gian xác nhận. Đang chờ máy chủ...";
            RefreshActions();
        }
    }

    private async Task ConfirmResignAsync()
    {
        if (MessageBox.Show("Bạn chắc chắn muốn đầu hàng ván này?", "Xác nhận đầu hàng", MessageBoxButtons.YesNo, MessageBoxIcon.Question) == DialogResult.Yes)
        {
            await MatchCommandAsync("Resign");
        }
    }

    private async Task SendChatAsync()
    {
        if (_match?.Status is not ("awaitingReady" or "active") || string.IsNullOrWhiteSpace(_chat.Text)) return;
        var reply = await RequestAsync("Chat", new ChatRequest(_match.MatchId, _chat.Text));
        if (reply.Ok == true) _chat.Clear();
    }

    private async Task<Packet> RequestAsync<T>(string type, T data)
    {
        if (_connection?.IsConnected != true) throw new IOException("Chưa kết nối máy chủ.");
        Packet reply = await _connection.RequestAsync(type, data);
        if (reply.Ok != true && _gameView.Visible)
            Notify(reply.Message ?? "Không thể thực hiện thao tác.", true);
        return reply;
    }

    private void HandleEvent(Packet packet)
    {
        switch (packet.Type)
        {
            case "LivePosition":
                var position = packet.Read<LivePosition>();
                if (_watching == position.Game.MatchId) _liveForm?.Display(position);
                break;
            case "ModeratorNotice":
                string notice = packet.Read<string>();
                if (_liveForm != null) _liveForm.ShowNotice(notice);
                else Notify(notice, true);
                if (_gameView.Visible) AddMessage(notice); else LobbyLine(notice);
                break;
            case "ResumeTicket":
                var ticket = packet.Read<ResumeTicket>();
                if (ticket.MatchId == _match?.MatchId) _ticket = ticket;
                break;
            case "OpponentConnection":
                var presence = packet.Read<OpponentConnection>();
                if (presence.MatchId == _match?.MatchId && _match.Status == "active")
                {
                    SetOpponentStatus(presence.SecondsLeft);
                    if (presence.SecondsLeft == 0) AddMessage("Đối thủ đã kết nối lại.");
                }
                break;
            case "ServerShutdown":
            case "SessionRevoked":
                _ticket = null;
                break;
            case "RoomExpired":
                SetWaiting(false);
                _lobbyConnStatus.Text = "Phòng đã hết hạn. Bạn có thể tạo mã mới.";
                break;
            case "GameInvite":
                ShowGameInvite(packet.Read<GameInvite>());
                break;
            case "GameInviteClosed":
                CloseGameInvite(packet.Read<GameInviteClosed>());
                break;
            case "MatchFound":
                _settingsDialog?.Close();
                _mateSound.Stop();
                Play(Cue.Match);
                ResetMoves();
                ClearRecovery();
                _resultOverlay.Visible = false;
                _readyCountdownLabel.ForeColor = Color.Gold;
                _chat.Clear();
                _messages.Clear();
                _whiteSeconds = _blackSeconds = 0;
                _review?.Close();

                SwitchView(_gameView);
                ApplyState(packet.Read<MatchState>(), trackMove: false);
                AddMessage(_match?.Mode == "practice" ? "Bấm Gợi ý để xem một nước đi. Đi lại sẽ đưa bàn cờ về trước nước bạn vừa đi. Thời gian đã dùng vẫn được tính." : "Đã tìm thấy đối thủ. Bấm Sẵn sàng để bắt đầu.");
                break;

            case "ReadyChanged":
            case "DrawChanged":
            case "MatchStarted":
            case "MoveApplied":
            case "MoveUndone":
            case "MatchEnded":
                ApplyState(packet.Read<MatchState>(), trackMove: true);
                break;

            case "RematchOffered":
                if (_match?.MatchId == packet.Read<MatchRequest>().MatchId)
                {
                    _resultOverlay.Visible = true;
                    _rematchButton.Text = "Nhận tái đấu";
                    AddMessage("Đối thủ muốn tái đấu.");
                }
                break;
            case "FriendChanged":
                RefreshSocial();
                break;
            case "LobbyMessage":
            case "ChatReceived":
                var chat = packet.Read<ChatMessage>();
                if (packet.Type == "LobbyMessage") _lobbyMessages.Append(chat.Text, chat.Sender);
                else if (chat.MatchId == _match?.MatchId) _messages.Append(chat.Text, chat.Sender);
                break;
        }
    }

    private Task ReturnToLobbyAsync()
    {
        StopAnimation();
        _readyTimer.Stop();
        _readyOverlay.Visible = false;
        _clockTimer.Stop();
        _resultOverlay.Visible = false;

        _match = null;
        _selectedIndex = null;
        _lastFromIndex = null;
        _lastToIndex = null;
        _isReady = false;
        FlipBoardIfNeeded(false);
        ApplyBoard(new string('.', 64));
        SetWaiting(false);
        _lobbyConnStatus.ForeColor = AccentGreen;
        _lobbyConnStatus.Text = "● Đã kết nối";
        SwitchView(_lobbyView);
        return LoadLobbyAsync();
    }

    private void ShowMatchResultOverlay(MatchState state, MatchResult result)
    {
        var (icon, color) = state switch
        {
            { Status: "aborted" } => ("×", Color.Silver),
            { WinnerId: null } => ("½", Color.Gold),
            _ when state.WinnerId == _user?.Id => ("🏆", AccentGreen),
            _ => ("🏳", Color.Coral)
        };
        _resultIconLabel.Text = icon;
        _resultAccentBar.BackColor = _resultIconLabel.ForeColor = color;
        _resultTitleLabel.Text = result.Title;
        _resultReasonLabel.Text = $"{result.Message}\n{state.Ply} lượt đi   •   {_whiteSeconds / 60:00}:{_whiteSeconds % 60:00} Trắng   /   {_blackSeconds / 60:00}:{_blackSeconds % 60:00} Đen";
        _reviewButton.Visible = _reviewAgain.Visible = state.Status == "finished" && state.Ply > 0;
        _newGame.Text = state.Mode switch { "practice" => "Chơi ván mới", "private" => "Tìm trận giải trí", _ => "⚔ Tìm ván mới" };
        _rematchButton.Text = state.Mode == "practice" ? "Đổi bên" : "Tái đấu";
        _rematchButton.Visible = state.Status == "finished";
        AddMessage(result.Message);

        CenterOverlay(_resultOverlay);
        _resultOverlay.Visible = true;
        _resultOverlay.BringToFront();
    }

    private void ApplyState(MatchState state, bool trackMove)
    {
        if (trackMove && (_match?.MatchId != state.MatchId || state.Version <= _match.Version)) return;
        bool practice = state.Mode == "practice";
        if (practice && trackMove && state.Ply < _played.Count)
        {
            RestoreMoves(_played.Take(state.Ply).ToArray());
            trackMove = false;
            AddMessage("Đã trở lại lượt của bạn.");
        }
        bool newMove = trackMove && _match?.Ply + 1 == state.Ply;
        if (newMove || !trackMove || state.Status != "active") ClearNotes();
        if (!trackMove || state.Status != "active") { StopAnimation(); CancelPremove(); }
        _match = state;
        _selectedIndex = null;

        bool amIWhite = IsAmIWhite(state);
        if (_premoves.Count == 0) _premoves.Clear();
        else if (amIWhite != (state.SideToMove == "white") && !_premoves.Rebuild(state.Board, amIWhite, state.CastlingRights))
        {
            RefreshPlanLabel();
            Notify("Đã hủy chuỗi đặt trước vì thế cờ đã thay đổi.");
        }
        FlipBoardIfNeeded(!amIWhite);
        if (state.LastMove is { } last)
        {
            _lastFromIndex = (last.Uci[1] - '1') * 8 + last.Uci[0] - 'a';
            _lastToIndex = (last.Uci[3] - '1') * 8 + last.Uci[2] - 'a';
            if (newMove) AnimateMove(last, state.InCheck);
            AppendMove(last);
        }
        ApplyBoard(state.Board);
        int balance = state.Board.Sum(c => (char.IsUpper(c) ? 1 : -1) * (char.ToUpperInvariant(c) switch
        { 'Q' => 9, 'R' => 5, 'B' or 'N' => 3, 'P' => 1, _ => 0 }));
        _material.Text = balance == 0 ? "Hai bên ngang quân" : $"{(balance > 0 ? "Trắng" : "Đen")} hơn {Math.Abs(balance)} điểm quân";
        _messageTitle.Text = practice ? "LUYỆN TẬP" : "💬 TRÒ CHUYỆN";
        _chat.Parent!.Visible = !practice;
        _hint.Visible = _undo.Visible = practice && state.Status == "active";
        _draw.Visible = !practice && state.Status == "active";
        _decline.Visible = _draw.Visible && state.DrawOfferedBy != null && state.DrawOfferedBy != _user?.Id;
        _draw.Text = _decline.Visible ? "Nhận hòa" : state.DrawOfferedBy == null ? "Xin hòa" : "Đã đề nghị hòa";
        _reviewAgain.Visible = false;

        string whiteText = $"♔ {state.White.Username} - Trắng" + (amIWhite ? " (Bạn)" : "");
        string blackText = $"♚ {state.Black.Username} - Đen" + (!amIWhite ? " (Bạn)" : "");

        _bottomPlayerName.Text = amIWhite ? whiteText : blackText;
        _topPlayerName.Text = amIWhite ? blackText : whiteText;
        SetPlayer(_topAvatar, amIWhite ? state.Black : state.White);
        SetPlayer(_bottomAvatar, amIWhite ? state.White : state.Black);
        UpdateClockLabels();

        bool waiting = state.Status == "awaitingReady";
        _isReady = amIWhite ? state.White.Ready : state.Black.Ready;
        _readyTimer.Enabled = _readyOverlay.Visible = waiting;
        _clockTimer.Enabled = _btnResign.Visible = state.Status == "active";
        _btnSync.Visible = !practice && (waiting || state.Status == "active");
        _btnBackLobby.Visible = !waiting && state.Status != "active";
        if (waiting)
        {
            _matchStatusBanner.Text = $"{MatchMode.Title(state.Mode)} • 10 phút";
            _readyTitleLabel.Text = practice ? "LUYỆN TẬP VỚI MÁY" : state.Mode == "private" ? "ĐẤU RIÊNG • GIỮ ELO" : "⚔ ĐÃ TÌM THẤY ĐỐI THỦ";
            _readyStatusLabel.Text = practice ? $"{MatchMode.Levels[state.Level - 1]}   •   Bạn cầm quân {(amIWhite ? "trắng" : "đen")}"
                : _isReady ? "Bạn đã sẵn sàng. Đang đợi đối thủ..."
                : state.White.Ready || state.Black.Ready ? "Đối thủ đã sẵn sàng!" : "Bấm Sẵn sàng để bắt đầu";
            OnReadyTick(this, EventArgs.Empty);
            CenterOverlay(_readyOverlay);
            _readyOverlay.BringToFront();
        }
        else if (MatchResult.FromState(state, _user?.Id) is { } result)
        {
            ClearRecovery();
            ShowResultSound(state);
            _matchStatusBanner.Text = result.Title;
            ShowMatchResultOverlay(state, result);
        }
        else
        {
            _matchStatusBanner.Text = (practice ? (amIWhite == (state.SideToMove == "white") ? "Đến lượt bạn" : "Máy đang suy nghĩ…")
                : MatchMode.Title(state.Mode) + (state.SideToMove == "white" ? " • Lượt Trắng" : " • Lượt Đen"))
                + (state.InCheck ? " • Đang bị chiếu!" : "");
        }
        RefreshActions();
        if (newMove) TryPremove();
    }

    private void ApplyBoard(string board)
    {
        if (board.Length != 64) return;

        _currentBoard = board;
        RefreshSquareColors();
    }

    private void OnClockTick(object? sender, EventArgs e)
    {
        if (_match is null || _match.Status != "active") return;
        UpdateClockLabels();
        UpdateNetworkStatus();
    }

    private void UpdateClockLabels()
    {
        bool amIWhite = _match is not null && IsAmIWhite(_match);
        bool whiteTurn = _match?.SideToMove.Equals("white", StringComparison.OrdinalIgnoreCase) == true;
        if (_match == null) return;
        long elapsed = _match.TurnStartedMs == 0 ? 0 : Math.Max(0, DateTimeOffset.UtcNow.ToUnixTimeMilliseconds() - _match.TurnStartedMs);
        static int Remaining(long used) => (int)Math.Max(0, (MatchMode.ClockMs - used + 999) / 1000);
        _whiteSeconds = Remaining(_match.WhiteMs + (whiteTurn ? elapsed : 0));
        _blackSeconds = Remaining(_match.BlackMs + (!whiteTurn ? elapsed : 0));

        string wTime = $"{_whiteSeconds / 60:00}:{_whiteSeconds % 60:00}";
        string bTime = $"{_blackSeconds / 60:00}:{_blackSeconds % 60:00}";

        _bottomClockLabel.Text = amIWhite ? wTime : bTime;
        _topClockLabel.Text = amIWhite ? bTime : wTime;

        bool bottomActive = amIWhite ? whiteTurn : !whiteTurn;
        _bottomClockLabel.BackColor = bottomActive ? (amIWhite ? _whiteSeconds : _blackSeconds) <= 10 ? Color.Firebrick : AccentGreen : CardDark;
        _bottomClockLabel.ForeColor = bottomActive ? Color.White : Color.Silver;
        _topClockLabel.BackColor = !bottomActive ? (amIWhite ? _blackSeconds : _whiteSeconds) <= 10 ? Color.Firebrick : AccentGreen : CardDark;
        _topClockLabel.ForeColor = !bottomActive ? Color.White : Color.Silver;
    }

    private void SwitchView(Panel target)
    {
        if (target != _lobbyView) ClearGameInvite();
        _editor?.Close();
        _profile?.Close();
        _friends?.Close();
        _lobbyTimer.Enabled = target == _lobbyView;
        AcceptButton = target == _authView ? _btnSubmitAuth : null;
        if (target == _authView)
        {
            _liveForm?.Close();
            _liveGames = [];
            _liveList.Items.Clear();
            _review?.Close();
            _settingsDialog?.Close();
            _latency.Text = "";
            LoadPreferences();
        }
        _authView.Visible = target == _authView;
        _lobbyView.Visible = target == _lobbyView;
        _gameView.Visible = target == _gameView;
    }

    private async Task DisconnectAsync()
    {
        _reconnecting?.Cancel();
        ClearRecovery();
        _readyTimer.Stop();
        _clockTimer.Stop();
        _readyOverlay.Visible = false;
        _resultOverlay.Visible = false;
        var old = _connection;
        _connection = null;
        if (old is not null)
        {
            if (old.IsConnected && _user != null)
            {
                using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(2));
                try { await old.RequestAsync("Logout", new { }, timeout.Token); }
                catch (Exception e) when (e is IOException or SocketException or OperationCanceledException or ObjectDisposedException) { }
            }
            await old.DisposeAsync();
        }
        _user = null;
        _match = null;
        SwitchView(_authView);
    }

    private void AddMessage(string message) => _messages.Append(message);

    private static Label FieldLabel(string text) => new()
    {
        Text = text,
        AutoSize = true,
        ForeColor = Color.Gainsboro,
        Font = new Font("Segoe UI", 9.5f, FontStyle.Bold),
        Margin = new(0, 8, 0, 3)
    };

    private static Button NavButton(string text, bool active)
    {
        var btn = new Button
        {
            Text = text,
            Width = 190,
            Height = 40,
            TextAlign = ContentAlignment.MiddleLeft,
            Padding = new(12, 0, 0, 0),
            FlatStyle = FlatStyle.Flat,
            BackColor = active ? SurfaceDark : Color.Transparent,
            ForeColor = active ? Color.White : Color.Silver,
            Font = new Font("Segoe UI", 10.5f, active ? FontStyle.Bold : FontStyle.Regular),
            Margin = new(0, 0, 0, 6)
        };
        btn.FlatAppearance.BorderSize = 0;
        return btn;
    }

    private Button StyledButton(string text, Func<Task> action, Color bg, Color fg)
    {
        var button = new Button
        {
            Text = text,
            AutoSize = true,
            BackColor = bg,
            ForeColor = fg,
            FlatStyle = FlatStyle.Flat,
            Cursor = Cursors.Hand,
            Padding = new(7, 4, 7, 4)
        };
        button.FlatAppearance.BorderSize = 0;
        button.Click += async (_, _) => await RunBusyAsync(action);
        _actions.Add(button);
        return button;
    }

    private Button StyledButton(string text, Action action, Color bg, Color fg) =>
        StyledButton(text, () => { action(); return Task.CompletedTask; }, bg, fg);

    private async Task RunBusyAsync(Func<Task> action)
    {
        if (_busy) return;
        _busy = true;
        foreach (var item in _actions) item.Enabled = false;
        try { await action(); }
        catch (Exception ex) when (ex is IOException or SocketException or AuthenticationException
            or TimeoutException or OperationCanceledException or ArgumentException or FormatException)
        {
            string msg = ex is AuthenticationException ? "Không xác thực được chứng chỉ máy chủ." : ex.Message;
            if (_authView.Visible) { _authStatus.ForeColor = Color.Coral; _authStatus.Text = msg; }
            else if (_lobbyView.Visible) _lobbyConnStatus.Text = $"⚠ {msg}";
            else AddMessage($"[Lỗi] {msg}");
        }
        finally
        {
            _busy = false;
            foreach (var item in _actions) item.Enabled = true;
            RefreshActions();
            TryPremove();
        }
    }

    private void Ui(Action action)
    {
        if (IsDisposed || Disposing || !IsHandleCreated) return;
        try { BeginInvoke(action); }
        catch (InvalidOperationException) { }
    }

    private async void OnClosing(object? sender, FormClosingEventArgs e)
    {
        _reconnecting?.Cancel();
        if (_connection is null) return;
        e.Cancel = true;
        await DisconnectAsync();
        Close();
    }
}
