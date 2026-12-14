using Shared;

namespace ChessClient;

public sealed partial class MainForm
{
    private readonly Button _friendsButton = NavButton("👥   Bạn bè", false);
    private FriendsForm? _friends;
    private ProfileForm? _profile;

    private void SetupSocial()
    {
        _messages.Main = _lobbyMessages.Main = this;
        foreach (var (tile, label) in new[] { (_myAvatar, _lobbyGreeting), (_topAvatar, _topPlayerName), (_bottomAvatar, _bottomPlayerName) })
        {
            tile.Cursor = label.Cursor = Cursors.Hand;
            tile.Click += (_, _) => OpenProfile(tile.Username);
            label.Click += (_, _) => OpenProfile(tile.Username);
        }
        _leaders.DrawMode = DrawMode.OwnerDrawFixed;
        _leaders.ItemHeight = LogicalToDeviceUnits(38);
        _leaders.DrawItem += DrawLeader;
        _leaders.Cursor = Cursors.Hand;
        _leaders.MouseClick += (_, e) =>
        {
            int index = _leaders.IndexFromPoint(e.Location);
            if (index >= 0 && _leaders.Items[index] is Standing row) OpenProfile(row.Username);
        };
        FormClosed += (_, _) => ClearPhotos();
    }

    private void OpenFriends()
    {
        if (_user == null) return;
        if (_friends != null) { _friends.Activate(); return; }
        _friends = new(this);
        _friends.FormClosed += (_, _) => _friends = null;
        _friends.Show(this);
    }

    private void OpenProfile(string? username)
    {
        if (username == null || _user == null) return;
        if (_profile?.Username == username) { _profile.Activate(); return; }
        _profile?.Close();
        _profile = new(this, username);
        _profile.FormClosed += (_, _) => _profile = null;
        _profile.Show(this);
    }

    private void Badge(int count) => _friendsButton.Text = "👥   Bạn bè" + (count > 0 ? $"  ({count})" : "");

    private async void RefreshSocial()
    {
        if (_user == null) return;
        _profile?.RefreshData();
        if (_friends != null) { _friends.RefreshData(); return; }
        var user = _user;
        try
        {
            var reply = await RequestAsync("People", new PeopleRequest("requests"));
            if (reply.Ok == true && _user == user && !IsDisposed) Badge(reply.Read<PeoplePage>().Incoming);
        }
        catch (Exception e) when (IsNetworkError(e)) { }
    }

    private static bool IsNetworkError(Exception ex) => ex is IOException or TimeoutException or OperationCanceledException
        or System.Net.Sockets.SocketException or ObjectDisposedException or System.Text.Json.JsonException;

    private static Button SocialButton(string text, bool primary = false)
    {
        var button = new Button { Text = text, AutoSize = true, AutoSizeMode = AutoSizeMode.GrowAndShrink,
            FlatStyle = FlatStyle.Flat, ForeColor = primary ? BgDark : Color.WhiteSmoke, Cursor = Cursors.Hand,
            BackColor = primary ? AccentGreen : CardDark, Padding = new(10, 5, 10, 5), Margin = new(0, 0, 8, 0) };
        button.FlatAppearance.BorderSize = 0;
        return button;
    }

    private static Label Caption(string text, float size = 10, bool bold = false) => new()
    {
        Text = text, Font = new("Segoe UI", size, bold ? FontStyle.Bold : FontStyle.Regular), AutoSize = true,
        ForeColor = Color.WhiteSmoke, UseMnemonic = false, Margin = new(0, 3, 12, 3), Anchor = AnchorStyles.Left
    };

    private static FlowLayoutPanel Row() => new() { AutoSize = true, Dock = DockStyle.Fill, WrapContents = false, Margin = new(0, 5, 0, 6) };

    private static void Empty(Control parent)
    {
        while (parent.Controls.Count > 0) parent.Controls[0].Dispose();
    }

    private static Label Presence(Person person)
    {
        var (text, color) = person.Status switch
        {
            "playing" => ("Đang thi đấu", Color.Orange),
            "online" => ("Trực tuyến", AccentGreen),
            _ => ("Ngoại tuyến", Color.Silver)
        };
        var status = Caption("●  " + text);
        status.ForeColor = color;
        return status;
    }

    private abstract class SocialForm : Form
    {
        protected readonly MainForm Main;
        protected readonly TableLayoutPanel LayoutGrid = new() { ColumnCount = 1, Dock = DockStyle.Fill, Padding = new(18) };
        protected readonly Label Feedback = Caption("");
        private int _version;
        private bool _changing;

        protected SocialForm(MainForm main, string title, int rows, int fill)
        {
            Main = main;
            Text = title;
            BackColor = BgDark;
            ForeColor = Color.WhiteSmoke;
            Font = new("Segoe UI", 10);
            AutoScaleDimensions = new(96, 96);
            AutoScaleMode = AutoScaleMode.Dpi;
            StartPosition = FormStartPosition.CenterParent;
            Load += (_, _) =>
            {
                var area = Screen.FromControl(main).WorkingArea;
                MinimumSize = new(Math.Min(area.Width, LogicalToDeviceUnits(660)), Math.Min(area.Height, LogicalToDeviceUnits(470)));
                Size = new(Math.Min(area.Width, LogicalToDeviceUnits(775)), Math.Min(area.Height, LogicalToDeviceUnits(610)));
                CenterToParent();
            };
            ShowInTaskbar = false;
            MinimizeBox = false;
            ClientSize = new(740, 555);
            LayoutGrid.ColumnStyles.Add(new(SizeType.Percent, 100));
            LayoutGrid.RowCount = rows;
            for (int i = 0; i < rows; i++) LayoutGrid.RowStyles.Add(i == fill ? new(SizeType.Percent, 100) : new(SizeType.AutoSize));
            Controls.Add(LayoutGrid);
            Feedback.ForeColor = Color.Wheat;
            LayoutGrid.Controls.Add(Feedback, 0, rows - 1);
            Shown += (_, _) => RefreshData();
        }

        public abstract void RefreshData();

        protected async Task<T?> LoadDataAsync<T>(string type, object request) where T : class
        {
            int version = ++_version;
            try
            {
                var reply = await Main.RequestAsync(type, request);
                if (IsDisposed || version != _version) return null;
                if (reply.Ok == true) return reply.Read<T>();
                Feedback.Text = reply.Message;
            }
            catch (Exception ex) when (IsNetworkError(ex)) { if (!IsDisposed) Feedback.Text = "Không thể tải dữ liệu. Hãy thử lại."; }
            return null;
        }

        protected void AddActions(Control host, Person person)
        {
            void Action(string label, string action, bool primary = false)
            {
                var button = SocialButton(label, primary);
                host.Controls.Add(button);
                button.Click += async (_, _) =>
                {
                    if (_changing) return;
                    if (action == "remove" && MessageBox.Show(this, $"Hủy kết bạn với {person.Username}?", "Bạn bè",
                        MessageBoxButtons.YesNo, MessageBoxIcon.Question) != DialogResult.Yes) return;
                    _changing = true;
                    try
                    {
                        if (action == "invite")
                        {
                            if (!Main._lobbyView.Visible || !Main._mode.Enabled || Main._busy)
                            {
                                Feedback.Text = "Hãy về sảnh và dừng tìm trận trước khi mời bạn chơi.";
                                return;
                            }
                            var sent = await Main.RequestAsync("InviteFriend", new InviteFriendRequest(person.Username, Main.SelectedColor));
                            if (!IsDisposed && sent.Ok != true) Feedback.Text = sent.Message;
                            return;
                        }
                        var reply = await Main.RequestAsync("Friend", new FriendAction(person.Username, action));
                        if (!IsDisposed) Feedback.Text = reply.Ok != true ? reply.Message : action switch
                        {
                            "send" => "Đã gửi lời mời.", "accept" => $"Bạn và {person.Username} đã trở thành bạn bè.",
                            "cancel" => "Đã thu hồi lời mời.", "decline" => "Đã từ chối lời mời.", _ => "Đã hủy kết bạn."
                        };
                        Main.RefreshSocial();
                    }
                    catch (Exception ex) when (IsNetworkError(ex)) { if (!IsDisposed) Feedback.Text = "Không cập nhật được lời mời."; }
                    finally { _changing = false; }
                };
            }
            switch (person.Relation)
            {
                case "none": Action("＋ Kết bạn", "send", true); break;
                case "friend":
                    if (person.Status == "online" && Main._lobbyView.Visible) Action("Mời chơi", "invite", true);
                    Action("Hủy kết bạn", "remove");
                    break;
                case "sent": Action("Thu hồi lời mời", "cancel"); break;
                case "received": Action("Đồng ý", "accept", true); Action("Từ chối", "decline"); break;
            }
        }
    }

    private sealed class FriendsForm : SocialForm
    {
        private readonly TextBox _search = new() { Dock = DockStyle.Fill, ForeColor = Color.White, BackColor = CardDark,
            PlaceholderText = "Nhập tên người chơi trên máy chủ…", MaxLength = 20, Visible = false, Margin = new(0, 6, 0, 12) };
        private readonly Panel _list = new() { AutoScroll = true, Dock = DockStyle.Fill, Margin = new(0, 6, 0, 8) };
        private readonly Button _prev = SocialButton("‹  Trước"), _next = SocialButton("Tiếp  ›");
        private readonly Label _page = Caption("Trang 1");
        private readonly Button[] _tabs = [SocialButton("Bạn bè"), SocialButton("Tìm kiếm"), SocialButton("Lời mời")];
        private readonly System.Windows.Forms.Timer _refresh = new() { Interval = 3000 };
        private readonly System.Windows.Forms.Timer _typing = new() { Interval = 280 };
        private string _tab = "friends";
        private int _offset;
        private Person[]? _shown;
        private bool _fetching;

        public FriendsForm(MainForm main) : base(main, "Bạn bè", 6, 3)
        {
            LayoutGrid.Controls.Add(Caption("Bạn bè", 18, true), 0, 0);
            var nav = Row();
            foreach (var (tab, button) in new[] { ("friends", _tabs[0]), ("search", _tabs[1]), ("requests", _tabs[2]) })
            {
                nav.Controls.Add(button);
                button.Click += (_, _) =>
                {
                    _tab = tab;
                    foreach (var item in _tabs) item.BackColor = item == button ? Color.FromArgb(66, 99, 42) : CardDark;
                    _search.Visible = tab == "search";
                    if (_search.Visible) _search.Focus();
                    _offset = 0;
                    Feedback.Text = "";
                    RefreshData();
                };
            }
            _tabs[0].BackColor = Color.FromArgb(66, 99, 42);
            LayoutGrid.Controls.Add(nav, 0, 1);
            LayoutGrid.Controls.Add(_search, 0, 2);
            LayoutGrid.Controls.Add(_list, 0, 3);
            var pages = Row();
            pages.Controls.AddRange([_prev, _page, _next]);
            LayoutGrid.Controls.Add(pages, 0, 4);
            _prev.Enabled = _next.Enabled = false;
            _prev.Click += (_, _) => { _offset = Math.Max(0, _offset - PeoplePage.Size); RefreshData(); };
            _next.Click += (_, _) => { _offset += PeoplePage.Size; RefreshData(); };
            _search.TextChanged += (_, _) => { _offset = 0; _typing.Stop(); _typing.Start(); };
            _typing.Tick += (_, _) => { _typing.Stop(); RefreshData(); };
            _refresh.Tick += (_, _) => { if (!_fetching && !_typing.Enabled) RefreshData(); };
            _refresh.Start();
            FormClosed += (_, _) => { _typing.Dispose(); _refresh.Dispose(); };
        }

        public override async void RefreshData()
        {
            _fetching = true;
            var request = new PeopleRequest(_tab, _tab == "search" ? _search.Text.Trim() : "", _offset);
            var page = await LoadDataAsync<PeoplePage>("People", request);
            _fetching = false;
            if (page == null || IsDisposed) return;
            if (_offset > 0 && page.Players.Length == 0) { _offset -= PeoplePage.Size; RefreshData(); return; }
            Main.Badge(page.Incoming);
            _tabs[2].Text = page.Incoming == 0 ? "Lời mời" : $"Lời mời ({page.Incoming})";
            _page.Text = $"Trang {_offset / PeoplePage.Size + 1}";
            _prev.Enabled = _offset > 0;
            _next.Enabled = page.More;
            if (_shown != null && _shown.SequenceEqual(page.Players) && _shown.Length > 0) return;
            _shown = page.Players;
            int scroll = -_list.AutoScrollPosition.Y;
            _list.SuspendLayout();
            Empty(_list);
            if (_shown.Length == 0) _list.Controls.Add(Caption(_tab switch
            {
                "friends" => "Chưa có bạn bè. Vào Tìm kiếm để gửi lời mời.", "requests" => "Chưa có lời mời nào.",
                _ => "Không tìm thấy người chơi phù hợp."
            }));
            foreach (var person in _shown.Reverse())
            {
                var line = new TableLayoutPanel { Dock = DockStyle.Top, Height = LogicalToDeviceUnits(76), BackColor = SurfaceDark,
                    Padding = new(10, 6, 4, 6), ColumnCount = 3, RowCount = 1 };
                line.ColumnStyles.Add(new(SizeType.AutoSize));
                line.ColumnStyles.Add(new(SizeType.Percent, 100));
                line.ColumnStyles.Add(new(SizeType.AutoSize));
                var avatar = new AvatarTile(48) { Size = LogicalToDeviceUnits(new Size(48, 48)) };
                avatar.Set(Main, person.Avatar);
                var identity = new FlowLayoutPanel { FlowDirection = FlowDirection.TopDown, WrapContents = false, Dock = DockStyle.Fill };
                var name = Caption($"{person.Username}   ·   {person.Elo} Elo", 11, true);
                identity.Controls.AddRange([name, Presence(person)]);
                foreach (var control in new Control[] { name, avatar, identity })
                {
                    control.Cursor = Cursors.Hand;
                    control.Click += (_, _) => Main.OpenProfile(person.Username);
                }
                var actions = Row();
                actions.Dock = DockStyle.None;
                actions.Anchor = AnchorStyles.Right;
                AddActions(actions, person);
                line.Controls.Add(avatar, 0, 0);
                line.Controls.Add(identity, 1, 0);
                line.Controls.Add(actions, 2, 0);
                _list.Controls.Add(line);
            }
            _list.ResumeLayout(true);
            _list.AutoScrollPosition = new(0, scroll);
        }
    }
}
