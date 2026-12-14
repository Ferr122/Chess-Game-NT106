using Shared;

namespace ChessClient;

public sealed partial class MainForm
{
    private readonly ComboBox _mode = new() { DropDownStyle = ComboBoxStyle.DropDownList, Width = 185, AccessibleName = "Loại trận" };
    private readonly ComboBox _roomColor = new() { DropDownStyle = ComboBoxStyle.DropDownList, Width = 143, AccessibleName = "Màu quân của bạn" };
    private readonly TextBox _roomCode = new() { CharacterCasing = CharacterCasing.Upper, MaxLength = 6, Width = 98,
        PlaceholderText = "Mã phòng", BackColor = BgDark, ForeColor = Color.White, AccessibleName = "Mã phòng" };
    private readonly FlowLayoutPanel _privateTools = new() { AutoSize = true, Dock = DockStyle.Fill, BackColor = SurfaceDark,
        Padding = new(10,6,10,6), Margin = new(0,0,0,12) };
    private readonly Label _inviteLabel = new() { AutoSize = true, ForeColor = Color.WhiteSmoke, Margin = new(6,8,8,0) };
    private Button _createRoom = null!, _joinRoom = null!, _copyRoom = null!;
    private string? _inviteCode;

    private Control PrivateRoomBar()
    {
        _mode.Items.AddRange(["Xếp hạng", "Giải trí", "Chơi với máy"]);
        _mode.SelectedIndex = 0;
        _difficulty.Items.AddRange(MatchMode.Levels.Select(level => $"Độ khó: {level}").ToArray());
        _difficulty.SelectedIndex = 0;
        _roomColor.Items.AddRange(["Ngẫu nhiên", "Cầm quân trắng", "Cầm quân đen"]);
        _roomColor.SelectedIndex = 0;
        _roomColor.Margin = _roomCode.Margin = new(5,7,5,0);
        _createRoom = StyledButton("Tạo phòng", CreateRoomAsync, CardDark, Color.White);
        _joinRoom = StyledButton("Vào phòng", JoinRoomAsync, CardDark, Color.White);
        _copyRoom = StyledButton("Sao chép mã", () =>
        {
            if (_inviteCode == null) return;
            try { Clipboard.SetText(_inviteCode); Notify("Đã sao chép mã phòng."); }
            catch (System.Runtime.InteropServices.ExternalException) { Notify("Không sao chép được. Hãy nhập mã thủ công.", true); }
        }, CardDark, Color.White);
        foreach (var b in new[] { _createRoom, _joinRoom, _copyRoom }) b.AutoSizeMode = AutoSizeMode.GrowAndShrink;
        _roomCode.KeyDown += (_, e) => { if (e.KeyCode == Keys.Enter) { e.SuppressKeyPress = true; _joinRoom.PerformClick(); } };
        _privateTools.Controls.AddRange([_inviteLabel, _roomColor, _difficulty, _createRoom, _roomCode, _joinRoom, _copyRoom]);
        _mode.SelectedIndexChanged += (_, _) => SetWaiting(false);
        SetWaiting(false);
        return _privateTools;
    }

    private void SetWaiting(bool waiting, string? code = null, string? friend = null)
    {
        _inviteCode = code;
        _btnFindOpponent.Text = PracticeSelected ? "BẮT ĐẦU" : "⚔   TÌM ĐỐI THỦ";
        _btnFindOpponent.Visible = !waiting;
        _btnCancelFind.Visible = waiting;
        _btnCancelFind.Text = friend != null ? "HỦY LỜI MỜI" : code == null ? "HỦY TÌM TRẬN" : "ĐÓNG PHÒNG";
        _practiceTab.Enabled = _mode.Enabled = !waiting;
        _privateTools.Visible = !waiting || code != null || friend != null;
        _roomColor.Visible = !waiting;
        _difficulty.Visible = !waiting && PracticeSelected;
        _createRoom.Visible = _roomCode.Visible = _joinRoom.Visible = !waiting && !PracticeSelected;
        _copyRoom.Visible = code != null;
        _inviteLabel.Text = friend != null ? $"Đã mời {friend}    •    Có hiệu lực 5 phút" :
            PracticeSelected ? "Màu quân của bạn" : code == null ? "Phòng riêng" : $"Mã phòng   {code}    •    Có hiệu lực 5 phút";
        if (!waiting) _roomCode.Clear();
    }

    private async Task CreateRoomAsync()
    {
        var reply = await RequestAsync("CreateRoom", new CreateRoomRequest(SelectedColor));
        if (reply.Ok != true) { Notify(reply.Message ?? "Không tạo được phòng.", true); return; }
        if (_match != null) return;
        SetWaiting(true, reply.Read<RoomCode>().Code);
        _lobbyConnStatus.Text = "Đang chờ người vào phòng • Không tính điểm Elo";
    }

    private async Task JoinRoomAsync()
    {
        var reply = await RequestAsync("JoinRoom", new RoomCode(_roomCode.Text.Trim()));
        if (reply.Ok != true) Notify(reply.Message ?? "Không vào được phòng.", true);
    }
    private readonly Label _stats = new() { ForeColor = Color.Gainsboro, AutoSize = true, Margin = new(6, 12, 6, 16) };
    private readonly ListBox _leaders = LobbyList(), _history = LobbyList();
    private readonly ChatPanel _lobbyMessages = new();
    private readonly TextBox _lobbyInput = new() { Dock = DockStyle.Fill, MaxLength = 500, BackColor = BgDark, ForeColor = Color.White, PlaceholderText = "Nhắn tin trong sảnh…" };
    private readonly System.Windows.Forms.Timer _lobbyTimer = new() { Interval = 15000 };
    private GameSummary[] _games = [];
    private bool _refreshing;
    private Button _draw = null!, _decline = null!, _reviewButton = null!, _reviewAgain = null!, _rematchButton = null!;
    private ReviewForm? _review;

    private static ListBox LobbyList() => new() { Dock = DockStyle.Fill, BorderStyle = BorderStyle.None,
        IntegralHeight = false, HorizontalScrollbar = true, BackColor = SurfaceDark, ForeColor = Color.White, Font = new("Segoe UI", 11) };

    private Control BuildLobbyTabs(Control guide)
    {
        var tabs = new TableLayoutPanel { Dock = DockStyle.Fill, RowCount = 2, ColumnCount = 1, Margin = new(0) };
        tabs.RowStyles.Add(new(SizeType.AutoSize));
        tabs.RowStyles.Add(new(SizeType.Percent, 100));
        var nav = new FlowLayoutPanel { Dock = DockStyle.Fill, AutoSize = true, Margin = new(0) };
        var pages = new Panel { Dock = DockStyle.Fill, BackColor = SurfaceDark, Padding = new(14), Margin = new(0) };
        tabs.Controls.Add(nav, 0, 0);
        tabs.Controls.Add(pages, 0, 1);
        Button? active = null;
        void Tab(string title, Control content, Control? bottom = null)
        {
            var tab = new Panel { Dock = DockStyle.Fill, Visible = false };
            tab.Controls.Add(content);
            if (bottom != null) { bottom.Dock = DockStyle.Bottom; tab.Controls.Add(bottom); }
            pages.Controls.Add(tab);
            var button = NavButton(title, false);
            button.Width = 129;
            button.Margin = new(0,0,4,0);
            button.TextAlign = ContentAlignment.MiddleCenter;
            button.Padding = new(0);
            void SelectTab()
            {
                if (active != null) { active.BackColor = BgDark; active.ForeColor = Color.Silver; }
                active = button;
                active.BackColor = SurfaceDark;
                active.ForeColor = AccentGreen;
                foreach (Control page in pages.Controls) page.Visible = page == tab;
            }
            button.Click += (_, _) => SelectTab();
            nav.Controls.Add(button);
            if (active == null) SelectTab();
        }
        var send = StyledButton("Gửi", SendLobbyAsync, AccentGreen, Color.White);
        var row = new TableLayoutPanel { AutoSize = true, ColumnCount = 2, RowCount = 1 };
        row.ColumnStyles.Add(new(SizeType.Percent, 100));
        row.ColumnStyles.Add(new(SizeType.AutoSize));
        row.Controls.Add(_lobbyInput, 0, 0);
        row.Controls.Add(send, 1, 0);
        _lobbyInput.KeyDown += (_, e) => { if (e.KeyCode == Keys.Enter) { e.SuppressKeyPress = true; send.PerformClick(); } };
        Tab("Trò chuyện", _lobbyMessages, row);
        var watch = StyledButton("Xem ván đã chọn", WatchAsync, AccentGreen, Color.White);
        _liveList.DoubleClick += (_, _) => watch.PerformClick();
        Tab("Xem trực tiếp", _liveList, watch);
        _liveList.VisibleChanged += async (_, _) =>
        {
            _liveTimer.Enabled = _liveList.Visible;
            if (_liveList.Visible) await RefreshLiveAsync();
        };
        _liveTimer.Tick += async (_, _) => await RefreshLiveAsync();
        FormClosed += (_, _) => _liveTimer.Dispose();
        var open = StyledButton("Xem lại ván đã chọn", async () =>
        {
            if (_history.SelectedIndex >= 0) await OpenReviewAsync(_games[_history.SelectedIndex]);
        }, CardDark, Color.White);
        _history.DoubleClick += (_, _) => open.PerformClick();
        Tab("Ván đã chơi", _history, open);
        Tab("Bảng điểm Elo", _leaders);
        Tab("Hướng dẫn", guide);
        _lobbyTimer.Tick += async (_, _) =>
        {
            if (_busy || !_lobbyView.Visible || _refreshing) return;
            try { await LoadLobbyAsync(); }
            catch (Exception ex) when (ex is IOException or TimeoutException or OperationCanceledException) { _lobbyConnStatus.Text = ex.Message; }
        };
        return tabs;
    }

    private async Task LoadLobbyAsync(object? avatar = null)
    {
        var user = _user;
        if (user == null) return;
        _refreshing = true;
        try
        {
            var packet = avatar != null ? await RequestAsync("Avatar", avatar) : await RequestAsync("Lobby", new { });
            if (_user != user || !_lobbyView.Visible) return;
            if (packet.Ok != true) { Notify(packet.Message ?? "Không tải được sảnh.", true); return; }
            var info = packet.Read<LobbyInfo>();
            var p = info.Me;
            if (avatar != null) { Notify("Đã lưu ảnh đại diện."); _profile?.RefreshData(); }
            _myAvatar.Set(this, p.Avatar, p.Username);
            _lobbyGreeting.Text = $"{p.Username}   •   {p.Elo} điểm Elo";
            _stats.Text = $"Thắng   {p.Wins}\nHòa       {p.Draws}\nThua     {p.Losses}\n\n●  {info.Online} trực tuyến";
            if (!_btnCancelFind.Visible)
            {
                _lobbyConnStatus.ForeColor = info.RulesAvailable ? AccentGreen : Color.Wheat;
                _lobbyConnStatus.Text = !info.RulesAvailable ? "● Đã kết nối   •   Chưa thể tạo ván vì máy chủ chưa có luật cờ"
                    : info.Engine ? "● Đã kết nối   •   Có thể phân tích ván cờ" : "● Đã kết nối";
            }
            string? selected = _history.SelectedIndex < 0 ? null : _games[_history.SelectedIndex].MatchId;
            _games = info.Games;
            _history.Items.Clear();
            foreach (var g in _games)
            {
                string rating = g.Mode == "ranked" && g.EloDelta is int delta ? $"   {delta:+0;-0;0} điểm Elo" : "";
                _history.Items.Add($"{g.Ended.LocalDateTime:dd/MM HH:mm}   {MatchMode.Title(g.Mode)}   {g.White}   {g.Result}   {g.Black}{rating}");
            }
            if (_games.Length > 0) _history.SelectedIndex = Math.Max(0, Array.FindIndex(_games, g => g.MatchId == selected));
            _leaders.Items.Clear();
            foreach (var s in info.Leaders) _leaders.Items.Add(s);
            if (info.Leaders.Length == 0) _leaders.Items.Add("Chưa có dữ liệu điểm Elo.");
        }
        finally { _refreshing = false; }
    }

    private async Task SendLobbyAsync()
    {
        if (string.IsNullOrWhiteSpace(_lobbyInput.Text)) return;
        string text = _lobbyInput.Text;
        var response = await RequestAsync("LobbyChat", new ChatRequest("", text));
        if (response.Ok != true) LobbyLine(response.Message ?? "Không gửi được tin.");
        else if (_lobbyInput.Text == text) _lobbyInput.Clear();
    }

    private void LobbyLine(string line) => _lobbyMessages.Append(line);

    private async Task RematchAsync()
    {
        if (_match is not { } match) return;
        var reply = await RequestAsync("Rematch", new MatchRequest(match.MatchId));
        if (_match == match) _resultReasonLabel.Text = reply.Ok != true ? reply.Message : match.Mode == "practice" ? "Đang mở ván mới…" : "Đang chờ đối thủ nhận lời…";
    }

    private Task ReviewCurrentAsync()
    {
        if (_match is not { Status: "finished" } m) return Task.CompletedTask;
        return OpenReviewAsync(new(m.MatchId, m.White.Username, m.Black.Username,
            m.WinnerId == null ? "1/2-1/2" : m.White.UserId == m.WinnerId ? "1-0" : "0-1", m.EndReason!, DateTimeOffset.Now, m.Mode));
    }

    private async Task OpenReviewAsync(GameSummary game)
    {
        List<PlayedMove> moves = [];
        while (true)
        {
            var packet = await RequestAsync("Replay", new ReplayRequest(game.MatchId, moves.Count));
            if (packet.Ok != true) { Notify(packet.Message ?? "Không tải được ván đấu.", true); return; }
            var page = packet.Read<ReplayPage>();
            moves.AddRange(page.Moves);
            if (moves.Count < page.Count && page.Moves.Length > 0) continue;
            if (_connection?.IsConnected != true || _match?.Status is "active" or "awaitingReady") return;
            using var review = new ReviewForm(game, page.StartBoard, moves.ToArray(), _connection, Palette);
            _review = review;
            try { review.ShowDialog(this); }
            finally { _review = null; }
            return;
        }
    }

    private string? ChoosePromotion()
    {
        using var dialog = new Form { Text = "Phong cấp", AutoSize = true, AutoSizeMode = AutoSizeMode.GrowAndShrink,
            FormBorderStyle = FormBorderStyle.FixedDialog, BackColor = SurfaceDark, StartPosition = FormStartPosition.CenterParent,
            MaximizeBox = false, MinimizeBox = false };
        var row = new FlowLayoutPanel { AutoSize = true, Padding = new(12), WrapContents = false };
        dialog.Controls.Add(row);
        foreach (var (title, code) in new[] { ("♛ Hậu", "q"), ("♜ Xe", "r"), ("♝ Tượng", "b"), ("♞ Mã", "n") })
        {
            var option = new Button { AutoSize = true, Text = title, ForeColor = Color.White, BackColor = CardDark, Padding = new(8), Font = new("Segoe UI", 13) };
            option.Click += (_, _) => { dialog.Tag = code; dialog.DialogResult = DialogResult.OK; };
            row.Controls.Add(option);
        }
        return dialog.ShowDialog(this) == DialogResult.OK ? dialog.Tag as string : null;
    }
}
