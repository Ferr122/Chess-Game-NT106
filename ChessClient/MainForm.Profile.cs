using Shared;

namespace ChessClient;

public sealed partial class MainForm
{
    private sealed class ProfileForm : SocialForm
    {
        public string Username { get; }
        private readonly Label _title = Caption("Đang tải hồ sơ…", 17, true);
        private readonly AvatarTile _portrait = new(92);
        private readonly FlowLayoutPanel _info = Row(), _actionsRow = Row(), _numbers = Row();
        private readonly Label _rates = Caption("");
        private readonly ListBox _log = LobbyList();
        private GameSummary[] _history = [];

        public ProfileForm(MainForm main, string username) : base(main, "Trang cá nhân", 7, 5)
        {
            Username = username;
            _portrait.Size = main.LogicalToDeviceUnits(new Size(92, 92));
            LayoutGrid.Controls.Add(_title, 0, 0);
            var header = Row();
            header.Padding = new(12);
            header.BackColor = SurfaceDark;
            var details = new FlowLayoutPanel { AutoSize = true, FlowDirection = FlowDirection.TopDown, WrapContents = false };
            _info.Dock = _actionsRow.Dock = DockStyle.None;
            details.Controls.AddRange([_info, _actionsRow]);
            header.Controls.AddRange([_portrait, details]);
            LayoutGrid.Controls.Add(header, 0, 1);
            LayoutGrid.Controls.Add(_numbers, 0, 2);
            LayoutGrid.Controls.Add(_rates, 0, 3);
            LayoutGrid.Controls.Add(Caption("Lịch sử đấu gần đây", 12, true), 0, 4);
            LayoutGrid.Controls.Add(_log, 0, 5);
            _log.DoubleClick += async (_, _) =>
            {
                if (Main._user?.Username != Username || !Main._lobbyView.Visible || _log.SelectedIndex < 0 || _history.Length == 0) return;
                var game = _history[_log.SelectedIndex];
                Close();
                await Main.RunBusyAsync(() => Main.OpenReviewAsync(game));
            };
        }

        public override async void RefreshData()
        {
            var data = await LoadDataAsync<PlayerProfile>("Profile", Username);
            if (data == null || IsDisposed) return;
            var player = data.Player;
            Text = _title.Text = player.Relation switch
            {
                "self" => "Trang cá nhân của tôi", "friend" => "Trang của bạn bè", _ => "Trang người chơi"
            };
            SuspendLayout();
            _portrait.Set(Main, player.Avatar);
            Empty(_info);
            _info.Controls.AddRange([Caption(player.Username, 14, true), Caption($"{player.Elo} Elo", 12, true), Presence(player)]);
            Empty(_actionsRow);
            if (player.Relation == "self")
            {
                if (Main._lobbyView.Visible)
                {
                    var edit = SocialButton("Đổi ảnh đại diện", true);
                    edit.Click += async (_, _) => await Main.RunBusyAsync(Main.EditAvatarAsync);
                    _actionsRow.Controls.Add(edit);
                }
            }
            else AddActions(_actionsRow, player);

            int total = data.Wins + data.Draws + data.Losses;
            string ratio = data.Losses == 0 ? data.Wins == 0 ? "—" : "∞" : ((double)data.Wins / data.Losses).ToString("0.00");
            string rate = total == 0 ? "—" : $"{100d * data.Wins / total:0.#}%";
            Empty(_numbers);
            foreach (var (name, value, color) in new[] { ("Tổng trận", total, Color.WhiteSmoke), ("Thắng", data.Wins, AccentGreen),
                ("Hòa", data.Draws, Color.Wheat), ("Thua", data.Losses, Color.LightCoral) })
            {
                var stat = Caption($"{name}   {value}", 11, true);
                stat.Padding = new(10, 8, 10, 8);
                stat.BackColor = SurfaceDark;
                stat.ForeColor = color;
                _numbers.Controls.Add(stat);
            }
            _rates.Text = $"Đấu với người    •    Tỷ lệ thắng  {rate}    •    W/L  {ratio}    •    {data.Seconds / 3600} giờ {data.Seconds / 60 % 60} phút";
            _history = data.Games;
            _log.Items.Clear();
            foreach (var game in _history)
            {
                bool white = game.White == player.Username;
                string opponent = white ? game.Black : game.White;
                string outcome = game.Result == "1/2-1/2" ? "Hòa" : (game.Result == "1-0") == white ? "Thắng" : "Thua";
                string elo = game.Mode == "ranked" && game.EloDelta is int delta ? $"   {delta:+0;-0;0} Elo" : "";
                _log.Items.Add($"  {game.Ended.LocalDateTime:dd/MM/yy HH:mm}     {MatchMode.Title(game.Mode)}     {opponent}     {outcome}{elo}");
            }
            if (_history.Length == 0) _log.Items.Add("  Chưa có ván đấu để hiển thị.");
            if (Feedback.Text.Length == 0) Feedback.Text = player.Relation == "self" ?
                Main._lobbyView.Visible ? "Nhấp đúp vào một ván để xem lại." : "" : "Chỉ hiển thị ván xếp hạng và giải trí công khai.";
            ResumeLayout(true);
        }
    }
}
