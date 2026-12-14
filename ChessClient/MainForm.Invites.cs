using Shared;

namespace ChessClient;

public sealed partial class MainForm
{
    private GameInvite? _gameInvite;
    private Form? _inviteDialog;

    private void ShowGameInvite(GameInvite invite)
    {
        ClearGameInvite();
        _gameInvite = invite;
        if (invite.Host == _user?.Username)
        {
            _profile?.Close();
            _friends?.Close();
            SetWaiting(true, friend: invite.Guest);
            _lobbyConnStatus.ForeColor = AccentGreen;
            _lobbyConnStatus.Text = "Chờ bạn nhận lời • Không tính Elo";
            return;
        }

        var dialog = _inviteDialog = new Form
        {
            Text = "Lời mời chơi cờ", BackColor = SurfaceDark, ForeColor = Color.WhiteSmoke,
            FormBorderStyle = FormBorderStyle.FixedDialog, StartPosition = FormStartPosition.CenterParent,
            ShowInTaskbar = false, MinimizeBox = false, MaximizeBox = false,
            AutoSize = true, AutoSizeMode = AutoSizeMode.GrowAndShrink, Font = new("Segoe UI", 10)
        };
        var panel = new FlowLayoutPanel { AutoSize = true, FlowDirection = FlowDirection.TopDown,
            WrapContents = false, Padding = new(18), Dock = DockStyle.Fill };
        var buttons = Row();
        var accept = SocialButton("Đồng ý", true);
        var decline = SocialButton("Từ chối");
        buttons.Controls.AddRange([accept, decline]);
        panel.Controls.AddRange([Caption($"{invite.Host} mời bạn chơi cờ", 13, true),
            Caption("Phòng riêng   •   10 phút mỗi bên   •   Không tính Elo"), buttons]);
        dialog.Controls.Add(panel);
        dialog.CancelButton = decline;
        accept.Click += async (_, _) => await RespondAsync(true);
        decline.Click += (_, _) => dialog.Close();
        dialog.FormClosed += async (_, _) =>
        {
            if (_inviteDialog == dialog && buttons.Enabled) await RespondAsync(false);
        };
        dialog.Shown += (_, _) => dialog.Location = new Point(Left + (Width - dialog.Width) / 2, Top + (Height - dialog.Height) / 2);
        dialog.Show(this);

        async Task RespondAsync(bool join)
        {
            if (_gameInvite != invite) return;
            buttons.Enabled = false;
            try
            {
                var reply = await RequestAsync(join ? "JoinRoom" : "DeclineInvite", new RoomCode(invite.Code));
                if (_gameInvite == invite && reply.Ok != true)
                {
                    ClearGameInvite();
                    Notify(reply.Message ?? "Lời mời không còn hiệu lực.", true);
                }
            }
            catch (Exception ex) when (IsNetworkError(ex))
            {
                if (_gameInvite != invite) return;
                if (!dialog.IsDisposed) buttons.Enabled = true;
                Notify("Không gửi được phản hồi cho lời mời.", true);
            }
        }
    }

    private void ClearGameInvite()
    {
        _gameInvite = null;
        var dialog = _inviteDialog;
        _inviteDialog = null;
        dialog?.Close();
    }

    private void CloseGameInvite(GameInviteClosed closed)
    {
        if (_gameInvite is not { } invite || invite.Code != closed.Code) return;
        bool host = invite.Host == _user?.Username;
        ClearGameInvite();
        if (host)
        {
            SetWaiting(false);
            _lobbyConnStatus.Text = "● Đã kết nối";
        }
        Notify(closed.Reason switch
        {
            "declined" => host ? $"{invite.Guest} đã từ chối lời mời." : "Đã từ chối lời mời chơi cờ.",
            "busy" => host ? $"{invite.Guest} đang bận." : "Đã đóng lời mời chơi cờ.",
            "expired" => "Lời mời chơi cờ đã hết hạn.",
            "disconnected" => "Bạn chơi đã ngắt kết nối.",
            _ => "Lời mời chơi cờ đã bị hủy."
        });
    }
}
