using System.Drawing;
using System.Drawing.Drawing2D;
using System.Net.Sockets;
using System.Security.Authentication;
using Shared;
using Shared.Networking;
using Shared.Protocol;

namespace ChessClient;

public sealed class MainForm : Form
{
    private static readonly Color BgDark = Color.FromArgb(38, 36, 33);
    private static readonly Color SurfaceDark = Color.FromArgb(48, 46, 43);
    private static readonly Color CardDark = Color.FromArgb(56, 53, 49);
    private static readonly Color AccentGreen = Color.FromArgb(129, 182, 76);
    private static readonly Color SquareLight = Color.FromArgb(238, 216, 180);
    private static readonly Color SquareDark = Color.FromArgb(119, 149, 86);
    private static readonly Color SquareSelected = Color.FromArgb(186, 202, 43);
    private static readonly Color SquareLastMove = Color.FromArgb(205, 210, 106);

    private readonly Panel _authView = new() { Dock = DockStyle.Fill, BackColor = BgDark };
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
    private readonly Panel _registerFieldsPanel = new() { AutoSize = true, Visible = false };
    private readonly Button _btnSubmitAuth;
    private readonly LinkLabel _lnkSwitchAuthMode = new() { Text = "Chưa có tài khoản? Tạo tài khoản mới", AutoSize = true, LinkColor = AccentGreen, ActiveLinkColor = Color.White };
    private readonly Label _authStatus = new() { AutoSize = true, MaximumSize = new(310, 0), ForeColor = Color.Coral, Text = "" };
    private bool _isRegisterMode;

    private readonly Label _lobbyGreeting = new() { AutoSize = true, Font = new Font("Segoe UI", 18, FontStyle.Bold), ForeColor = Color.White };
    private readonly Label _lobbyConnStatus = new() { AutoSize = true, ForeColor = AccentGreen, Text = "● Đã kết nối tới Server" };
    private readonly Button _btnFindOpponent;
    private readonly Button _btnCancelFind;
    private readonly ListBox _lobbyChatList = new() { Dock = DockStyle.Fill, BackColor = SurfaceDark, ForeColor = Color.Gainsboro, BorderStyle = BorderStyle.None };
    private readonly TextBox _lobbyChatInput = new() { Dock = DockStyle.Fill, BackColor = BgDark, ForeColor = Color.White, BorderStyle = BorderStyle.FixedSingle, PlaceholderText = "Trò chuyện sảnh chờ..." };

    private readonly TableLayoutPanel _board = new() { ColumnCount = 9, RowCount = 9, Dock = DockStyle.Fill, Margin = new(0) };
    private readonly Button[] _squares = new Button[64];
    private readonly Label[] _rankLabels = new Label[8];
    private readonly Label[] _fileLabels = new Label[8];

    private readonly Label _topPlayerName = new() { AutoSize = true, Font = new Font("Segoe UI", 11, FontStyle.Bold), ForeColor = Color.White };
    private readonly Label _topClockLabel = new() { AutoSize = true, Font = new Font("Consolas", 13, FontStyle.Bold), Padding = new(10, 4, 10, 4), BackColor = SurfaceDark, ForeColor = Color.Silver, Text = "10:00" };
    private readonly Label _bottomPlayerName = new() { AutoSize = true, Font = new Font("Segoe UI", 11, FontStyle.Bold), ForeColor = Color.White };
    private readonly Label _bottomClockLabel = new() { AutoSize = true, Font = new Font("Consolas", 13, FontStyle.Bold), Padding = new(10, 4, 10, 4), BackColor = SurfaceDark, ForeColor = Color.Silver, Text = "10:00" };

    private readonly Label _matchStatusBanner = new() { AutoSize = true, Font = new Font("Segoe UI", 10, FontStyle.Bold), ForeColor = Color.Gold, Text = "Chờ sẵn sàng..." };
    private readonly Label _demoHintLabel = new() { AutoSize = true, Font = new Font("Segoe UI", 9.5f, FontStyle.Bold), ForeColor = AccentGreen, Visible = false };

    private readonly Button _btnReady;
    private readonly Button _btnOfferDraw;
    private readonly Button _btnResign;
    private readonly Button _btnBackLobby;
    private bool _iResigned;
    private bool _isReady;

    private readonly System.Windows.Forms.Timer _readyTimer = new() { Interval = 1000 };
    private int _readySecondsLeft = 15;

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
    private readonly Label _readyCountdownLabel = new() { AutoSize = true, Anchor = AnchorStyles.None, TextAlign = ContentAlignment.MiddleCenter, Font = new Font("Segoe UI", 22, FontStyle.Bold), ForeColor = Color.Gold, Text = "15s", Margin = new(24, 4, 24, 6) };
    private readonly Label _readyStatusLabel = new() { AutoSize = true, MaximumSize = new(420, 0), Anchor = AnchorStyles.None, TextAlign = ContentAlignment.MiddleCenter, Font = new Font("Segoe UI", 10), ForeColor = Color.Silver, Text = "Bấm Sẵn sàng trong 15 giây để bắt đầu", Margin = new(24, 4, 24, 14) };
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
    private readonly ListBox _messages = new() { Dock = DockStyle.Fill, BackColor = SurfaceDark, ForeColor = Color.WhiteSmoke, BorderStyle = BorderStyle.None, HorizontalScrollbar = true };
    private readonly TextBox _chat = new() { Dock = DockStyle.Fill, MaxLength = 500, PlaceholderText = "Nhập tin nhắn trong trận và Enter...", BackColor = BgDark, ForeColor = Color.White, BorderStyle = BorderStyle.FixedSingle };

    private readonly System.Windows.Forms.Timer _clockTimer = new() { Interval = 1000 };
    private int _whiteSeconds = 600;
    private int _blackSeconds = 600;

    private readonly List<Button> _actions = [];
    private ChessConnection? _connection;
    private MatchState? _match;
    private UserInfo? _user;
    private bool _busy;
    private int? _selectedIndex;
    private int? _lastFromIndex;
    private int? _lastToIndex;
    private string _prevBoard = new('.', 64);
    private string _currentBoard = new('.', 64);
    private int _plyCount;
    private bool _isFlipped;

    public MainForm()
    {
        Text = "Chess.com — Cờ Vua Trực Tuyến (Online Chess NT106)";
        Size = new(1220, 820);
        MinimumSize = new(1024, 720);
        StartPosition = FormStartPosition.CenterScreen;
        BackColor = BgDark;
        Font = new Font("Segoe UI", 10);

        _btnSubmitAuth = StyledButton("ĐĂNG NHẬP", SubmitAuthAsync, AccentGreen, Color.White);
        _btnFindOpponent = StyledButton("⚔ TÌM ĐỐI THỦ (PLAY ONLINE)", FindMatchAsync, AccentGreen, Color.White);
        _btnCancelFind = StyledButton("✖ HỦY TÌM TRẬN", CancelMatchAsync, Color.FromArgb(180, 55, 55), Color.White);
        _btnCancelFind.Visible = false;

        _btnReady = StyledButton("✔ Sẵn sàng", () => MatchCommandAsync("Ready"), AccentGreen, Color.White);
        _btnOverlayReady = StyledButton("✔ SẴN SÀNG", () => MatchCommandAsync("Ready"), AccentGreen, Color.White);
        _btnOverlayLeave = StyledButton("⬅ Quay về sảnh chờ", ReturnToLobbyAsync, CardDark, Color.Gainsboro);
        _btnOverlayLeave.Visible = false;

        _btnOfferDraw = StyledButton("½ Xin hòa", OfferDrawAsync, CardDark, Color.White);
        _btnResign = StyledButton("🏳 Đầu hàng", ConfirmResignAsync, Color.FromArgb(180, 55, 55), Color.White);
        _btnBackLobby = StyledButton("⬅ Sảnh chờ", ReturnToLobbyAsync, Color.FromArgb(30, 120, 190), Color.White);
        _btnBackLobby.Visible = false;

        _clockTimer.Tick += OnClockTick;
        _readyTimer.Tick += OnReadyTick;

        BuildAuthView();
        BuildLobbyView();
        BuildGameView();

        Controls.Add(_gameView);
        Controls.Add(_lobbyView);
        Controls.Add(_authView);

        ApplyBoard(new string('.', 64), trackMove: false);
        FormClosing += OnClosing;
    }

    private void BuildAuthView()
    {
        var split = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 2, RowCount = 1, Margin = new(0) };
        split.ColumnStyles.Add(new(SizeType.Percent, 55));
        split.ColumnStyles.Add(new(SizeType.Percent, 45));

        var artPanel = new Panel { Dock = DockStyle.Fill, BackColor = Color.FromArgb(30, 28, 26) };
        artPanel.Resize += (_, _) => artPanel.Invalidate();
        artPanel.Paint += (_, e) =>
        {
            var g = e.Graphics;
            g.SmoothingMode = SmoothingMode.AntiAlias;
            g.TextRenderingHint = System.Drawing.Text.TextRenderingHint.AntiAlias;

            int tile = 52;
            int boardSize = tile * 6;
            int boardX = (artPanel.Width - boardSize) / 2;
            int startY = Math.Max(40, (artPanel.Height - 500) / 2);

            for (int r = 0; r < 6; r++)
                for (int c = 0; c < 6; c++)
                {
                    using var b = new SolidBrush((r + c) % 2 == 0 ? Color.FromArgb(55, 70, 42) : Color.FromArgb(44, 42, 39));
                    g.FillRectangle(b, boardX + c * tile, startY + r * tile, tile, tile);
                }

            using var pieceFont = new Font("Segoe UI Symbol", 115, FontStyle.Bold);
            SizeF rookSize = g.MeasureString("♜", pieceFont);
            float rookX = boardX + (boardSize - rookSize.Width) / 2f;
            float rookY = startY + (boardSize - rookSize.Height) / 2f;

            using var shadowBrush = new SolidBrush(Color.FromArgb(140, 0, 0, 0));
            g.DrawString("♜", pieceFont, shadowBrush, rookX + 5, rookY + 6);

            using var rookBrush = new SolidBrush(AccentGreen);
            g.DrawString("♜", pieceFont, rookBrush, rookX, rookY);

            using var brandFont = new Font("Segoe UI", 22, FontStyle.Bold);
            using var subFont = new Font("Segoe UI", 11);
            using var badgeFont = new Font("Segoe UI", 9.5f, FontStyle.Bold);

            string titleText = "CHESS.COM — NT106";
            string subText = "Đấu trường Cờ Vua Trực Tuyến theo mô hình Client - Server";
            string badgeText = "● Thi đấu thời gian thực   ● Ghép trận tự động   ● Đồng bộ TCP";

            float y1 = startY + boardSize + 28;
            SizeF titleSize = g.MeasureString(titleText, brandFont);
            g.DrawString(titleText, brandFont, Brushes.White, (artPanel.Width - titleSize.Width) / 2f, y1);

            float y2 = y1 + titleSize.Height + 10;
            SizeF subSize = g.MeasureString(subText, subFont);
            g.DrawString(subText, subFont, Brushes.Silver, (artPanel.Width - subSize.Width) / 2f, y2);

            float y3 = y2 + subSize.Height + 14;
            SizeF badgeSize = g.MeasureString(badgeText, badgeFont);
            g.DrawString(badgeText, badgeFont, new SolidBrush(AccentGreen), (artPanel.Width - badgeSize.Width) / 2f, y3);
        };

        var rightWrapper = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 3, RowCount = 3, BackColor = BgDark };
        rightWrapper.ColumnStyles.Add(new(SizeType.Percent, 50));
        rightWrapper.ColumnStyles.Add(new(SizeType.AutoSize));
        rightWrapper.ColumnStyles.Add(new(SizeType.Percent, 50));
        rightWrapper.RowStyles.Add(new(SizeType.Percent, 50));
        rightWrapper.RowStyles.Add(new(SizeType.AutoSize));
        rightWrapper.RowStyles.Add(new(SizeType.Percent, 50));

        var card = new Panel { Width = 380, AutoSize = true, BackColor = SurfaceDark, Padding = new(32, 28, 32, 28) };
        var stack = new FlowLayoutPanel { FlowDirection = FlowDirection.TopDown, AutoSize = true, WrapContents = false };

        _password.Dock = DockStyle.Fill;
        _password.Margin = new(0);
        var passRow = new TableLayoutPanel { Width = 300, Height = 36, ColumnCount = 2, RowCount = 1, Margin = new(0) };
        passRow.ColumnStyles.Add(new(SizeType.Percent, 100));
        passRow.ColumnStyles.Add(new(SizeType.Absolute, 36));
        var btnTogglePass = new Button
        {
            Text = "👁",
            Dock = DockStyle.Fill,
            FlatStyle = FlatStyle.Flat,
            BackColor = CardDark,
            ForeColor = Color.White,
            Margin = new(4, 0, 0, 0)
        };
        btnTogglePass.FlatAppearance.BorderSize = 0;
        btnTogglePass.Click += (_, _) => _password.UseSystemPasswordChar = !_password.UseSystemPasswordChar;
        passRow.Controls.Add(_password, 0, 0);
        passRow.Controls.Add(btnTogglePass, 1, 0);

        var regFlow = new FlowLayoutPanel { FlowDirection = FlowDirection.TopDown, AutoSize = true, WrapContents = false, Margin = new(0) };
        regFlow.Controls.AddRange([
            FieldLabel("Xác nhận mật khẩu:"), _confirmPassword,
            FieldLabel("Email (dùng để khôi phục mật khẩu):"), _email
        ]);
        _registerFieldsPanel.Controls.Add(regFlow);

        _btnSubmitAuth.Width = 300;
        _btnSubmitAuth.Height = 42;
        _btnSubmitAuth.Font = new Font("Segoe UI", 11, FontStyle.Bold);

        _lnkSwitchAuthMode.Click += (_, _) =>
        {
            _isRegisterMode = !_isRegisterMode;
            _registerFieldsPanel.Visible = _isRegisterMode;
            _authHeader.Text = _isRegisterMode ? "TẠO TÀI KHOẢN" : "ĐĂNG NHẬP";
            _btnSubmitAuth.Text = _isRegisterMode ? "ĐĂNG KÝ TÀI KHOẢN" : "ĐĂNG NHẬP";
            _lnkSwitchAuthMode.Text = _isRegisterMode ? "Đã có tài khoản? Quay lại đăng nhập" : "Chưa có tài khoản? Tạo tài khoản mới";
            _authStatus.Text = "";
        };

        var extraLinks = new FlowLayoutPanel { AutoSize = true, Margin = new(0, 8, 0, 0) };
        var lnkReset = new LinkLabel { Text = "Quên mật khẩu?", AutoSize = true, LinkColor = Color.Silver, Margin = new(0, 0, 16, 0) };
        lnkReset.Click += async (_, _) => await ResetAsync();
        var lnkCfg = new LinkLabel { Text = "Cấu hình IP/Port", AutoSize = true, LinkColor = Color.Silver };
        lnkCfg.Click += (_, _) => _serverConfigPanel.Visible = !_serverConfigPanel.Visible;
        extraLinks.Controls.AddRange([lnkReset, lnkCfg]);

        var cfgFlow = new FlowLayoutPanel { FlowDirection = FlowDirection.TopDown, AutoSize = true, Margin = new(0, 8, 0, 0) };
        var hpRow = new FlowLayoutPanel { AutoSize = true };
        hpRow.Controls.AddRange([new Label { Text = "Host:", ForeColor = Color.Silver, AutoSize = true, Padding = new(0, 4, 0, 0) }, _host, _port, _tls]);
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

        card.Controls.Add(stack);
        rightWrapper.Controls.Add(card, 1, 1);

        split.Controls.Add(artPanel, 0, 0);
        split.Controls.Add(rightWrapper, 1, 0);
        _authView.Controls.Add(split);
    }

    private void BuildLobbyView()
    {
        var layout = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 2, RowCount = 1, Margin = new(0) };
        layout.ColumnStyles.Add(new(SizeType.Absolute, 230));
        layout.ColumnStyles.Add(new(SizeType.Percent, 100));

        var sidebar = new Panel { Dock = DockStyle.Fill, BackColor = Color.FromArgb(30, 28, 26), Padding = new(16, 24, 16, 24) };
        var sideStack = new FlowLayoutPanel { FlowDirection = FlowDirection.TopDown, Dock = DockStyle.Fill, WrapContents = false };

        var logo = new Label { Text = "♞ Chess.com\n     NT106 EDITION", Font = new Font("Segoe UI", 14, FontStyle.Bold), ForeColor = Color.White, AutoSize = true, Margin = new(0, 0, 0, 28) };
        var navPlay = NavButton("⚔  Thi đấu ngay", true);
        var navRank = NavButton("🏆  Bảng xếp hạng", false);
        var navHist = NavButton("📜  Lịch sử đấu", false);
        navRank.Click += (_, _) => MessageBox.Show("Bảng xếp hạng sẽ tự cập nhật sau khi Server đồng bộ dữ liệu trận đấu.", "Thông báo");
        navHist.Click += (_, _) => MessageBox.Show("Lịch sử đấu được lưu tự động trên Server sau mỗi ván cờ.", "Thông báo");

        var btnLogout = StyledButton("🚪 Đăng xuất", DisconnectAsync, CardDark, Color.LightCoral);
        btnLogout.Width = 190;
        btnLogout.Margin = new(0, 30, 0, 0);

        sideStack.Controls.AddRange([logo, navPlay, navRank, navHist, btnLogout]);
        sidebar.Controls.Add(sideStack);

        var mainArea = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 1, RowCount = 2, Padding = new(24) };
        mainArea.RowStyles.Add(new(SizeType.AutoSize));
        mainArea.RowStyles.Add(new(SizeType.Percent, 100));

        var heroCard = new Panel { Dock = DockStyle.Fill, AutoSize = true, BackColor = SurfaceDark, Padding = new(24), Margin = new(0, 0, 0, 18) };
        var heroFlow = new FlowLayoutPanel { FlowDirection = FlowDirection.TopDown, AutoSize = true, WrapContents = false };
        var modeDesc = new Label { Text = "Chế độ Cờ tiêu chuẩn 10 phút (Rapid 10|0) • Kiểm tra luật Server-Authoritative", ForeColor = Color.Silver, AutoSize = true, Margin = new(0, 4, 0, 16) };

        _btnFindOpponent.Width = 320;
        _btnFindOpponent.Height = 48;
        _btnFindOpponent.Font = new Font("Segoe UI", 12, FontStyle.Bold);
        _btnCancelFind.Width = 320;
        _btnCancelFind.Height = 48;
        _btnCancelFind.Font = new Font("Segoe UI", 12, FontStyle.Bold);

        heroFlow.Controls.AddRange([_lobbyGreeting, _lobbyConnStatus, modeDesc, _btnFindOpponent, _btnCancelFind]);
        heroCard.Controls.Add(heroFlow);

        var bottomGrid = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 2, RowCount = 1 };
        bottomGrid.ColumnStyles.Add(new(SizeType.Percent, 45));
        bottomGrid.ColumnStyles.Add(new(SizeType.Percent, 55));

        var guideCard = new Panel { Dock = DockStyle.Fill, BackColor = SurfaceDark, Padding = new(18), Margin = new(0, 0, 12, 0) };
        guideCard.Controls.Add(new Label
        {
            Dock = DockStyle.Fill,
            ForeColor = Color.Gainsboro,
            Text = "📋 HƯỚNG DẪN THI ĐẤU NHANH\n\n"
                 + "1. Nhấn nút 'TÌM ĐỐI THỦ' để vào hàng đợi ghép cặp tự động.\n"
                 + "2. Khi tìm thấy đối thủ, hệ thống tự động mở bàn cờ và chia màu quân Trắng / Đen.\n"
                 + "3. Nhấn 'Sẵn sàng' trong vòng 15 giây để bắt đầu tính giờ 10:00.\n"
                 + "4. Click quân cờ của bạn (sáng vàng) rồi click ô đích để di chuyển."
        });

        var lobbyChatCard = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 1, RowCount = 3, BackColor = SurfaceDark, Padding = new(14) };
        lobbyChatCard.RowStyles.Add(new(SizeType.AutoSize));
        lobbyChatCard.RowStyles.Add(new(SizeType.Percent, 100));
        lobbyChatCard.RowStyles.Add(new(SizeType.Absolute, 34));

        var chatTitle = new Label { Text = "💬 TRÒ CHUYỆN SẢNH CHỜ", Font = new Font("Segoe UI", 10, FontStyle.Bold), ForeColor = Color.White, AutoSize = true, Margin = new(0, 0, 0, 8) };
        _lobbyChatList.Items.Add("[System] Chào mừng đến với Sảnh chờ Chess Online NT106!");
        _lobbyChatInput.KeyDown += (_, e) =>
        {
            if (e.KeyCode == Keys.Enter && !string.IsNullOrWhiteSpace(_lobbyChatInput.Text))
            {
                e.SuppressKeyPress = true;
                _lobbyChatList.Items.Add($"[{DateTime.Now:HH:mm}] {_user?.Username ?? "Bạn"}: {_lobbyChatInput.Text.Trim()}");
                _lobbyChatInput.Clear();
            }
        };

        lobbyChatCard.Controls.Add(chatTitle, 0, 0);
        lobbyChatCard.Controls.Add(_lobbyChatList, 0, 1);
        lobbyChatCard.Controls.Add(_lobbyChatInput, 0, 2);

        bottomGrid.Controls.Add(guideCard, 0, 0);
        bottomGrid.Controls.Add(lobbyChatCard, 1, 0);

        mainArea.Controls.Add(heroCard, 0, 0);
        mainArea.Controls.Add(bottomGrid, 0, 1);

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
        _btnOverlayReady.AutoSize = true;
        _btnOverlayReady.Padding = new(16, 10, 16, 10);
        _btnOverlayReady.Margin = new(28, 6, 28, 6);
        _btnOverlayReady.Font = new Font("Segoe UI", 10.5f, FontStyle.Bold);

        _btnOverlayLeave.Dock = DockStyle.Fill;
        _btnOverlayLeave.AutoSize = true;
        _btnOverlayLeave.Padding = new(14, 8, 14, 8);
        _btnOverlayLeave.Margin = new(28, 4, 28, 6);

        layout.Controls.Add(topBar, 0, 0);
        layout.Controls.Add(_readyTitleLabel, 0, 1);
        layout.Controls.Add(_readyCountdownLabel, 0, 2);
        layout.Controls.Add(_readyStatusLabel, 0, 3);
        layout.Controls.Add(_btnOverlayReady, 0, 4);
        layout.Controls.Add(_btnOverlayLeave, 0, 5);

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

        var btnNewMatch = StyledButton("⚔ Tìm ván mới", async () =>
        {
            _resultOverlay.Visible = false;
            await ReturnToLobbyAsync();
            await FindMatchAsync();
        }, AccentGreen, Color.White);
        btnNewMatch.Dock = DockStyle.Fill;
        btnNewMatch.AutoSize = true;
        btnNewMatch.Padding = new(16, 10, 16, 10);
        btnNewMatch.Margin = new(28, 4, 28, 6);
        btnNewMatch.Font = new Font("Segoe UI", 10.5f, FontStyle.Bold);

        var bottomRow = new TableLayoutPanel
        {
            Dock = DockStyle.Fill,
            AutoSize = true,
            AutoSizeMode = AutoSizeMode.GrowAndShrink,
            ColumnCount = 2,
            RowCount = 1,
            Margin = new(28, 4, 28, 6)
        };
        bottomRow.ColumnStyles.Add(new(SizeType.Percent, 50));
        bottomRow.ColumnStyles.Add(new(SizeType.Percent, 50));

        var btnReviewBoard = StyledButton("👁 Xem bàn cờ", () => { _resultOverlay.Visible = false; }, CardDark, Color.Gainsboro);
        btnReviewBoard.Dock = DockStyle.Fill;
        btnReviewBoard.AutoSize = true;
        btnReviewBoard.Padding = new(10, 8, 10, 8);
        btnReviewBoard.Margin = new(0, 0, 5, 0);

        var btnLobby = StyledButton("⬅ Sảnh chờ", async () =>
        {
            _resultOverlay.Visible = false;
            await ReturnToLobbyAsync();
        }, Color.FromArgb(30, 120, 190), Color.White);
        btnLobby.Dock = DockStyle.Fill;
        btnLobby.AutoSize = true;
        btnLobby.Padding = new(10, 8, 10, 8);
        btnLobby.Margin = new(5, 0, 0, 0);

        bottomRow.Controls.Add(btnReviewBoard, 0, 0);
        bottomRow.Controls.Add(btnLobby, 1, 0);

        layout.Controls.Add(_resultAccentBar, 0, 0);
        layout.Controls.Add(_resultIconLabel, 0, 1);
        layout.Controls.Add(_resultTitleLabel, 0, 2);
        layout.Controls.Add(_resultReasonLabel, 0, 3);
        layout.Controls.Add(btnNewMatch, 0, 4);
        layout.Controls.Add(bottomRow, 0, 5);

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

        var topHud = CreateHudBar(_topPlayerName, _topClockLabel);
        var bottomHud = CreateHudBar(_bottomPlayerName, _bottomClockLabel);

        var boardFrame = new Panel { Dock = DockStyle.Fill, Padding = new(6), BackColor = SurfaceDark, Margin = new(0, 6, 0, 6) };
        BuildBoardGrid();
        BuildReadyOverlay();
        BuildResultOverlay();
        boardFrame.Controls.Add(_readyOverlay);
        boardFrame.Controls.Add(_resultOverlay);
        boardFrame.Resize += (_, _) =>
        {
            CenterOverlay(_readyOverlay);
            CenterOverlay(_resultOverlay);
        };
        _readyOverlay.SizeChanged += (_, _) => CenterOverlay(_readyOverlay);
        _resultOverlay.SizeChanged += (_, _) => CenterOverlay(_resultOverlay);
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
        rightColumn.RowStyles.Add(new(SizeType.Absolute, 48));

        var statusBox = new FlowLayoutPanel { FlowDirection = FlowDirection.TopDown, AutoSize = true, Dock = DockStyle.Fill, BackColor = SurfaceDark, Padding = new(12) };
        statusBox.Controls.AddRange([_matchStatusBanner, _demoHintLabel]);

        var actionBar = new FlowLayoutPanel { AutoSize = true, Dock = DockStyle.Fill, Margin = new(0, 8, 0, 8) };
        actionBar.Controls.AddRange([_btnReady, _btnOfferDraw, _btnResign, _btnBackLobby]);

        var movePanel = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 1, RowCount = 2, BackColor = SurfaceDark, Padding = new(10), Margin = new(0, 0, 0, 8) };
        movePanel.RowStyles.Add(new(SizeType.AutoSize));
        movePanel.RowStyles.Add(new(SizeType.Percent, 100));
        movePanel.Controls.Add(new Label { Text = "📜 BIÊN BẢN NƯỚC ĐI (MOVE LIST)", Font = new Font("Segoe UI", 9.5f, FontStyle.Bold), ForeColor = Color.White, AutoSize = true, Margin = new(0, 0, 0, 6) }, 0, 0);
        movePanel.Controls.Add(_moveList, 0, 1);

        var chatPanel = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 1, RowCount = 2, BackColor = SurfaceDark, Padding = new(10) };
        chatPanel.RowStyles.Add(new(SizeType.AutoSize));
        chatPanel.RowStyles.Add(new(SizeType.Percent, 100));
        chatPanel.Controls.Add(new Label { Text = "💬 TRÒ CHUYỆN TRONG TRẬN", Font = new Font("Segoe UI", 9.5f, FontStyle.Bold), ForeColor = Color.White, AutoSize = true, Margin = new(0, 0, 0, 6) }, 0, 0);
        chatPanel.Controls.Add(_messages, 0, 1);

        var chatInputBar = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 2, RowCount = 1, Margin = new(0, 6, 0, 0) };
        chatInputBar.ColumnStyles.Add(new(SizeType.Percent, 100));
        chatInputBar.ColumnStyles.Add(new(SizeType.AutoSize));
        var btnSend = StyledButton("Send", SendChatAsync, AccentGreen, Color.White);
        chatInputBar.Controls.Add(_chat, 0, 0);
        chatInputBar.Controls.Add(btnSend, 1, 0);

        _chat.KeyDown += async (_, e) =>
        {
            if (e.KeyCode == Keys.Enter)
            {
                e.SuppressKeyPress = true;
                await SendChatAsync();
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

    private static TableLayoutPanel CreateHudBar(Label nameLabel, Label clockLabel)
    {
        var bar = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 2, RowCount = 1, Height = 48, BackColor = SurfaceDark, Padding = new(10, 6, 10, 6) };
        bar.ColumnStyles.Add(new(SizeType.Percent, 100));
        bar.ColumnStyles.Add(new(SizeType.AutoSize));
        nameLabel.Padding = new(0, 4, 0, 0);
        bar.Controls.Add(nameLabel, 0, 0);
        bar.Controls.Add(clockLabel, 1, 0);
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
            btn.Paint += (_, e) => DrawSquarePiece(e.Graphics, btn, capturedScreenIdx);
            btn.Click += async (_, _) => await OnSquareClickedAsync(capturedScreenIdx);
            _squares[screenIdx] = btn;
            _board.Controls.Add(btn, col + 1, row);
        }
        RefreshSquareColors();
    }

    private void DrawSquarePiece(Graphics g, Button btn, int screenIdx)
    {
        if (_currentBoard.Length != 64) return;
        int boardIdx = ScreenToBoardIndex(screenIdx);
        char piece = _currentBoard[boardIdx];
        if (piece == '.') return;

        const string pieces = "KQRBNPkqrbnp";
        const string symbols = "♚♛♜♝♞♟♚♛♜♝♞♟";
        int index = pieces.IndexOf(piece);
        if (index < 0) return;

        bool isWhitePiece = index < 6;
        string symbol = symbols[index].ToString();

        g.SmoothingMode = SmoothingMode.AntiAlias;
        g.TextRenderingHint = System.Drawing.Text.TextRenderingHint.AntiAlias;

        float fontSize = Math.Max(18f, btn.Height * 0.58f);
        using var font = new Font("Segoe UI Symbol", fontSize, FontStyle.Bold, GraphicsUnit.Pixel);
        using var sf = new StringFormat { Alignment = StringAlignment.Center, LineAlignment = StringAlignment.Center };
        var rect = new RectangleF(0, 2, btn.Width, btn.Height);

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
        if (_match is null || _busy || _currentBoard.Length != 64) return;
        int boardIdx = ScreenToBoardIndex(screenIdx);
        bool amIWhite = IsAmIWhite(_match);
        char clickedPiece = _currentBoard[boardIdx];

        if (_selectedIndex == boardIdx)
        {
            _selectedIndex = null;
            RefreshSquareColors();
            return;
        }

        if (_selectedIndex is null)
        {
            if (clickedPiece == '.') return;
            if (amIWhite && !char.IsUpper(clickedPiece)) return;
            if (!amIWhite && !char.IsLower(clickedPiece)) return;

            _selectedIndex = boardIdx;
            RefreshSquareColors();
            return;
        }

        if (clickedPiece != '.' && ((amIWhite && char.IsUpper(clickedPiece)) || (!amIWhite && char.IsLower(clickedPiece))))
        {
            _selectedIndex = boardIdx;
            RefreshSquareColors();
            return;
        }

        string fromSq = IndexToAlgebraic(_selectedIndex.Value);
        string toSq = IndexToAlgebraic(boardIdx);
        _selectedIndex = null;
        RefreshSquareColors();

        await RunBusyAsync(async () =>
        {
            await RequestAsync("Move", new MoveRequest(_match.MatchId, _match.Version, fromSq, toSq));
        });
    }

    private static string IndexToAlgebraic(int boardIdx) => $"{(char)('a' + (boardIdx % 8))}{(boardIdx / 8) + 1}";

    private void RefreshSquareColors()
    {
        for (int screenIdx = 0; screenIdx < 64; screenIdx++)
        {
            int boardIdx = ScreenToBoardIndex(screenIdx);
            int rank = boardIdx / 8;
            int file = boardIdx % 8;

            if (_selectedIndex == boardIdx)
                _squares[screenIdx].BackColor = SquareSelected;
            else if (_lastFromIndex == boardIdx || _lastToIndex == boardIdx)
                _squares[screenIdx].BackColor = SquareLastMove;
            else
                _squares[screenIdx].BackColor = (file + rank) % 2 == 0 ? SquareDark : SquareLight;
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
        if (_connection?.IsConnected == true) return;
        _authStatus.ForeColor = Color.Silver;
        _authStatus.Text = "Đang kết nối tới máy chủ...";
        var connection = await ChessConnection.ConnectAsync(_host.Text.Trim(), (int)_port.Value,
            _tls.Checked, CancellationToken.None, _pin.Text.Trim());
        _connection = connection;
        connection.EventReceived += packet => Ui(() => HandleEvent(packet));
        connection.Disconnected += reason => Ui(() =>
        {
            if (_connection != connection) return;
            _readyTimer.Stop();
            _clockTimer.Stop();
            _user = null;
            _match = null;
            SwitchView(_authView);
            _authStatus.ForeColor = Color.Coral;
            _authStatus.Text = $"Mất kết nối: {reason}";
        });
        connection.Start();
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
            var reply = await RequestAsync("Register", new RegisterRequest(_username.Text, _email.Text, _password.Text));
            _authStatus.ForeColor = reply.Ok == true ? AccentGreen : Color.Coral;
            _authStatus.Text = reply.Message ?? (reply.Ok == true ? "Đăng ký thành công! Hãy chuyển sang Đăng nhập." : "Đăng ký thất bại.");
        }
        else
        {
            Packet packet = await RequestAsync("Login", new LoginRequest(_username.Text, _password.Text));
            if (packet.Ok == true)
            {
                _user = packet.Read<UserInfo>();
                _password.Clear();
                _authStatus.Text = "";
                _lobbyGreeting.Text = $"Xin chào, {_user.Username}!";
                _btnFindOpponent.Visible = true;
                _btnCancelFind.Visible = false;
                SwitchView(_lobbyView);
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
        var reply = await RequestAsync("FindMatch", new { });
        if (reply.Ok == true)
        {
            _lobbyConnStatus.ForeColor = AccentGreen;
            _lobbyConnStatus.Text = "⏳ Đang tìm đối thủ trong hàng đợi...";
            _btnFindOpponent.Visible = false;
            _btnCancelFind.Visible = true;
        }
        else
        {
            _lobbyConnStatus.ForeColor = Color.Coral;
            _lobbyConnStatus.Text = $"⚠ {reply.Message ?? "Không thể tìm trận lúc này."}";
        }
    }

    private async Task CancelMatchAsync()
    {
        await RequestAsync("CancelMatch", new { });
        _lobbyConnStatus.ForeColor = AccentGreen;
        _lobbyConnStatus.Text = "● Đã kết nối tới Server";
        _btnFindOpponent.Visible = true;
        _btnCancelFind.Visible = false;
    }

    private async Task MatchCommandAsync(string type)
    {
        if (_match is null) return;
        var reply = await RequestAsync(type, new MatchRequest(_match.MatchId));
        if (reply.Ok == true)
        {
            if (type == "Ready")
            {
                _isReady = true;
                _readyStatusLabel.Text = "✔ Bạn đã sẵn sàng — Đang đợi đối thủ bấm...";
                UpdateReadyButtonState();
            }
            ApplyState(reply.Read<MatchState>(), trackMove: true);
        }
    }

    private void UpdateReadyButtonState()
    {
        bool matchActive = string.Equals(_match?.Status, "active", StringComparison.OrdinalIgnoreCase);
        bool locked = _isReady || matchActive || _readySecondsLeft <= 0;

        Color bg = locked ? Color.FromArgb(70, 68, 64) : AccentGreen;
        Color fg = locked ? Color.DarkGray : Color.White;

        _btnReady.Enabled = !locked;
        _btnReady.BackColor = bg;
        _btnReady.ForeColor = fg;
        _btnReady.Text = _isReady ? "✔ Đã sẵn sàng" : "✔ Sẵn sàng";

        _btnOverlayReady.Enabled = !locked;
        _btnOverlayReady.BackColor = bg;
        _btnOverlayReady.ForeColor = fg;
        _btnOverlayReady.Text = _isReady ? "✔ ĐÃ SẴN SÀNG (ĐỢI ĐỐI THỦ)" : "✔ SẴN SÀNG";
    }

    private void OnReadyTick(object? sender, EventArgs e)
    {
        if (_match is null || string.Equals(_match.Status, "active", StringComparison.OrdinalIgnoreCase))
        {
            _readyTimer.Stop();
            _readyOverlay.Visible = false;
            return;
        }

        _readySecondsLeft--;
        if (_readySecondsLeft > 0)
        {
            _readyCountdownLabel.Text = $"{_readySecondsLeft}s";
            if (_readySecondsLeft <= 5) _readyCountdownLabel.ForeColor = Color.Coral;
        }
        else
        {
            _readyTimer.Stop();
            _readyCountdownLabel.Text = "0s";
            _readyCountdownLabel.ForeColor = Color.Coral;
            _readyStatusLabel.Text = _isReady
                ? "Hết 15s — Đối thủ không bấm sẵn sàng."
                : "Hết 15s xác nhận sẵn sàng!";
            _btnOverlayLeave.Visible = true;
            UpdateReadyButtonState();
        }
    }

    private static void OfferDrawAsync() =>
        MessageBox.Show("Tính năng đề nghị hòa sẽ gửi thông báo xác nhận tới đối thủ khi Server mở rộng hỗ trợ gói DRAW_REQUEST.", "Xin hòa", MessageBoxButtons.OK, MessageBoxIcon.Information);

    private async Task ConfirmResignAsync()
    {
        if (MessageBox.Show("Bạn chắc chắn muốn đầu hàng ván này?", "Xác nhận đầu hàng", MessageBoxButtons.YesNo, MessageBoxIcon.Question) == DialogResult.Yes)
        {
            _iResigned = true;
            await MatchCommandAsync("Resign");
        }
    }

    private async Task SendChatAsync()
    {
        if (_match is null || string.IsNullOrWhiteSpace(_chat.Text)) return;
        var reply = await RequestAsync("Chat", new ChatRequest(_match.MatchId, _chat.Text));
        if (reply.Ok == true) _chat.Clear();
    }

    private async Task<Packet> RequestAsync<T>(string type, T data)
    {
        if (_connection?.IsConnected != true) throw new IOException("Chưa kết nối máy chủ.");
        Packet reply = await _connection.RequestAsync(type, data);
        if (reply.Ok != true && _gameView.Visible)
            AddMessage($"[System] {reply.Message}");
        return reply;
    }

    private void HandleEvent(Packet packet)
    {
        switch (packet.Type)
        {
            case "MatchFound":
                _iResigned = false;
                _isReady = false;
                _readySecondsLeft = 15;
                _resultOverlay.Visible = false;
                _btnOverlayLeave.Visible = false;
                _readyCountdownLabel.ForeColor = Color.Gold;
                _readyCountdownLabel.Text = "15s";
                _readyStatusLabel.Text = "Bấm Sẵn sàng trong 15 giây để bắt đầu";

                _messages.Items.Clear();
                _moveList.Items.Clear();
                _plyCount = 0;
                _whiteSeconds = 600;
                _blackSeconds = 600;
                _lastFromIndex = null;
                _lastToIndex = null;
                _prevBoard = new('.', 64);

                _btnBackLobby.Visible = false;
                _btnReady.Visible = true;
                _btnOfferDraw.Visible = true;
                _btnResign.Visible = true;

                SwitchView(_gameView);
                ApplyState(packet.Read<MatchState>(), trackMove: false);
                UpdateReadyButtonState();
                CenterOverlay(_readyOverlay);
                _readyOverlay.Visible = true;
                _readyOverlay.BringToFront();
                _readyTimer.Start();

                AddMessage("[System] Ghép trận thành công! Bạn có 15 giây để bấm Sẵn sàng.");
                break;

            case "ReadyChanged":
            case "MatchStarted":
            case "MoveApplied":
                ApplyState(packet.Read<MatchState>(), trackMove: packet.Type == "MoveApplied");
                if (packet.Type == "ReadyChanged" && !_isReady)
                {
                    _readyStatusLabel.Text = "⚡ Đối thủ đã sẵn sàng! Hãy bấm Sẵn sàng ngay.";
                }
                if (packet.Type == "MatchStarted")
                {
                    _readyTimer.Stop();
                    _readyOverlay.Visible = false;
                    _isReady = true;
                    UpdateReadyButtonState();
                    _clockTimer.Start();
                    AddMessage("[System] Cả hai đã sẵn sàng! Trận đấu bắt đầu.");
                }
                break;

            case "MatchEnded":
                _readyTimer.Stop();
                _readyOverlay.Visible = false;
                _clockTimer.Stop();
                ApplyState(packet.Read<MatchState>(), trackMove: true);
                _btnReady.Visible = false;
                _btnOfferDraw.Visible = false;
                _btnResign.Visible = false;
                _btnBackLobby.Visible = true;
                AddMessage($"[System] Trận đấu kết thúc: {_match?.EndReason ?? "Hoàn tất"}");
                ShowMatchResultOverlay();
                break;

            case "ChatReceived":
                var data = packet.Data;
                AddMessage($"{data.GetProperty("sender").GetProperty("username").GetString()}: {data.GetProperty("text").GetString()}");
                break;
        }
    }

    private async Task ReturnToLobbyAsync()
    {
        _readyTimer.Stop();
        _readyOverlay.Visible = false;
        _clockTimer.Stop();
        _resultOverlay.Visible = false;

        if (_match is not null && !string.Equals(_match.Status, "finished", StringComparison.OrdinalIgnoreCase) && _connection?.IsConnected == true)
        {
            try { await _connection.RequestAsync("Resign", new MatchRequest(_match.MatchId)); }
            catch { }
        }

        _match = null;
        _selectedIndex = null;
        _lastFromIndex = null;
        _lastToIndex = null;
        _prevBoard = new('.', 64);
        _isReady = false;
        _iResigned = false;
        FlipBoardIfNeeded(false);
        ApplyBoard(new string('.', 64), trackMove: false);
        _btnFindOpponent.Visible = true;
        _btnCancelFind.Visible = false;
        _lobbyConnStatus.ForeColor = AccentGreen;
        _lobbyConnStatus.Text = "● Đã kết nối tới Server";
        SwitchView(_lobbyView);
    }

    private void ShowMatchResultOverlay()
    {
        if (_match is null) return;

        bool amIWhite = IsAmIWhite(_match);
        string status = _match.Status ?? "";
        string reason = _match.EndReason ?? "Ván đấu đã kết thúc";
        string combined = $"{status} {reason}".ToLowerInvariant();

        bool isDraw = combined.Contains("draw") || combined.Contains("stalemate") || combined.Contains("hòa");

        bool iLost = _iResigned
                  || (amIWhite && (combined.Contains("blackwon") || combined.Contains("black_won") || combined.Contains("whiteresigned")))
                  || (!amIWhite && (combined.Contains("whitewon") || combined.Contains("white_won") || combined.Contains("blackresigned")));

        bool iWon = !iLost && !isDraw && (
                    reason.Equals("Resigned", StringComparison.OrdinalIgnoreCase)
                 || combined.Contains("opponentleft")
                 || combined.Contains("opponentresigned")
                 || (amIWhite && (combined.Contains("whitewon") || combined.Contains("white_won") || combined.Contains("blackresigned")))
                 || (!amIWhite && (combined.Contains("blackwon") || combined.Contains("black_won") || combined.Contains("whiteresigned")))
                 || (combined.Contains((_user?.Username ?? "---").ToLowerInvariant()) && combined.Contains("win"))
                 );

        if (isDraw)
        {
            _resultAccentBar.BackColor = Color.FromArgb(230, 162, 60);
            _resultIconLabel.ForeColor = Color.FromArgb(230, 162, 60);
            _resultIconLabel.Text = "🤝";
            _resultTitleLabel.Text = "HÒA CỜ!";
            _resultReasonLabel.Text = "Ván đấu kết thúc hòa";
        }
        else if (iWon)
        {
            _resultAccentBar.BackColor = AccentGreen;
            _resultIconLabel.ForeColor = AccentGreen;
            _resultIconLabel.Text = "🏆";
            _resultTitleLabel.Text = "CHIẾN THẮNG!";
            _resultReasonLabel.Text = reason.Equals("Resigned", StringComparison.OrdinalIgnoreCase) || reason.Equals("OpponentLeft", StringComparison.OrdinalIgnoreCase)
                ? "Đối thủ đã đầu hàng / rời trận"
                : reason;
        }
        else
        {
            _resultAccentBar.BackColor = Color.FromArgb(217, 83, 79);
            _resultIconLabel.ForeColor = Color.FromArgb(217, 83, 79);
            _resultIconLabel.Text = "🏳";
            _resultTitleLabel.Text = "THẤT BẠI!";
            _resultReasonLabel.Text = _iResigned ? "Bạn đã đầu hàng" : reason;
        }

        CenterOverlay(_resultOverlay);
        _resultOverlay.Visible = true;
        _resultOverlay.BringToFront();
    }

    private void ApplyState(MatchState state, bool trackMove)
    {
        if (_match?.MatchId == state.MatchId && state.Version < _match.Version) return;
        _match = state;

        bool amIWhite = IsAmIWhite(state);
        FlipBoardIfNeeded(!amIWhite);
        ApplyBoard(state.Board, trackMove);

        string whiteText = $"♔ {state.White.Username} — Quân Trắng" + (amIWhite ? " (Bạn)" : "");
        string blackText = $"♚ {state.Black.Username} — Quân Đen" + (!amIWhite ? " (Bạn)" : "");

        _bottomPlayerName.Text = amIWhite ? whiteText : blackText;
        _topPlayerName.Text = amIWhite ? blackText : whiteText;
        UpdateClockLabels();

        _matchStatusBanner.Text = $"Trạng thái: {state.Status}  |  Lượt đi: {state.SideToMove.ToUpper()}";
        if (state.NextDemoMove is { Length: > 0 } move)
        {
            _demoHintLabel.Visible = true;
            _demoHintLabel.Text = $"Gợi ý nước demo: {move}";
        }
        else _demoHintLabel.Visible = false;
    }

    private void ApplyBoard(string board, bool trackMove)
    {
        if (board.Length != 64) return;

        if (trackMove && _prevBoard.Length == 64 && _prevBoard != board)
        {
            int from = -1, to = -1;
            for (int i = 0; i < 64; i++)
            {
                if (_prevBoard[i] != '.' && board[i] == '.') from = i;
                else if (_prevBoard[i] != board[i] && board[i] != '.') to = i;
            }
            if (from >= 0 && to >= 0)
            {
                _lastFromIndex = from;
                _lastToIndex = to;
                _plyCount++;
                string side = _plyCount % 2 == 1 ? "Trắng" : "Đen";
                int moveNum = (_plyCount + 1) / 2;
                _moveList.Items.Add($"{moveNum}. {side}: {IndexToAlgebraic(from)} → {IndexToAlgebraic(to)}");
                _moveList.TopIndex = _moveList.Items.Count - 1;
            }
        }
        _prevBoard = board;
        _currentBoard = board;
        RefreshSquareColors();

        for (int screenIdx = 0; screenIdx < 64; screenIdx++)
            _squares[screenIdx].Invalidate();
    }

    private void OnClockTick(object? sender, EventArgs e)
    {
        if (_match is null || _match.Status != "active") return;
        if (_match.SideToMove.Equals("white", StringComparison.OrdinalIgnoreCase) && _whiteSeconds > 0) _whiteSeconds--;
        else if (_blackSeconds > 0) _blackSeconds--;
        UpdateClockLabels();
    }

    private void UpdateClockLabels()
    {
        bool amIWhite = _match is not null && IsAmIWhite(_match);
        bool whiteTurn = _match?.SideToMove.Equals("white", StringComparison.OrdinalIgnoreCase) == true;

        string wTime = $"{_whiteSeconds / 60:00}:{_whiteSeconds % 60:00}";
        string bTime = $"{_blackSeconds / 60:00}:{_blackSeconds % 60:00}";

        _bottomClockLabel.Text = amIWhite ? wTime : bTime;
        _topClockLabel.Text = amIWhite ? bTime : wTime;

        bool bottomActive = amIWhite ? whiteTurn : !whiteTurn;
        _bottomClockLabel.BackColor = bottomActive ? AccentGreen : CardDark;
        _bottomClockLabel.ForeColor = bottomActive ? Color.White : Color.Silver;
        _topClockLabel.BackColor = !bottomActive ? AccentGreen : CardDark;
        _topClockLabel.ForeColor = !bottomActive ? Color.White : Color.Silver;
    }

    private void SwitchView(Panel target)
    {
        _authView.Visible = target == _authView;
        _lobbyView.Visible = target == _lobbyView;
        _gameView.Visible = target == _gameView;
    }

    private async Task DisconnectAsync()
    {
        _readyTimer.Stop();
        _clockTimer.Stop();
        _readyOverlay.Visible = false;
        _resultOverlay.Visible = false;
        var old = _connection;
        _connection = null;
        if (old is not null) await old.DisposeAsync();
        _user = null;
        _match = null;
        SwitchView(_authView);
    }

    private void AddMessage(string message)
    {
        if (_messages.Items.Count >= 200) _messages.Items.RemoveAt(0);
        _messages.Items.Add($"[{DateTime.Now:HH:mm}] {message}");
        _messages.TopIndex = _messages.Items.Count - 1;
    }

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
            Padding = new(12, 6, 12, 6)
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
            or TimeoutException or OperationCanceledException or ArgumentException)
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
            UpdateReadyButtonState();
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
        if (_connection is null) return;
        e.Cancel = true;
        await DisconnectAsync();
        Close();
    }
}