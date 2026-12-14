using Shared;

namespace ChessClient;

public sealed partial class MainForm
{
    private sealed class ChatPanel : Panel
    {
        internal MainForm Main = null!;
        private readonly TableLayoutPanel _rows = new() { Dock = DockStyle.Top, AutoSize = true,
            AutoSizeMode = AutoSizeMode.GrowAndShrink, ColumnCount = 1, Margin = new(0) };

        public ChatPanel()
        {
            AutoScroll = true;
            DoubleBuffered = true;
            BackColor = SurfaceDark;
            Dock = DockStyle.Fill;
            _rows.ColumnStyles.Add(new(SizeType.Percent, 100));
            Controls.Add(_rows);
        }

        public void Clear() => Empty(_rows);

        public void Append(string text, UserInfo? sender = null)
        {
            var row = new TableLayoutPanel { Dock = DockStyle.Fill, AutoSize = true, ColumnCount = 2,
                RowCount = 2, Margin = new(0, 3, 0, 6) };
            row.ColumnStyles.Add(new(SizeType.AutoSize));
            row.ColumnStyles.Add(new(SizeType.Percent, 100));
            row.RowStyles.Add(new(SizeType.AutoSize));
            row.RowStyles.Add(new(SizeType.AutoSize));
            if (sender != null)
            {
                var avatar = new AvatarTile(32) { Size = LogicalToDeviceUnits(new Size(32, 32)), Cursor = Cursors.Hand, Anchor = AnchorStyles.Top };
                avatar.Set(Main, sender.Avatar);
                var name = Caption($"{sender.Username}    ·    {DateTime.Now:HH:mm}", 9, true);
                name.Margin = new(0);
                name.ForeColor = AccentGreen;
                name.Cursor = Cursors.Hand;
                name.Click += (_, _) => Main.OpenProfile(sender.Username);
                avatar.Click += (_, _) => Main.OpenProfile(sender.Username);
                row.Controls.Add(avatar, 0, 0);
                row.SetRowSpan(avatar, 2);
                row.Controls.Add(name, 1, 0);
            }
            var body = Caption(sender == null ? $"{DateTime.Now:HH:mm}    {text}" : text);
            body.Margin = new(0);
            body.Dock = DockStyle.Fill;
            if (sender == null) body.ForeColor = Color.Silver;
            row.Controls.Add(body, 1, 1);
            _rows.SuspendLayout();
            if (_rows.Controls.Count >= 150) _rows.Controls[0].Dispose();
            _rows.Controls.Add(row);
            _rows.ResumeLayout(true);
            ScrollControlIntoView(row);
        }
    }
}
