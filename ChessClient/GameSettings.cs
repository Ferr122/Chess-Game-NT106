using System.Text.Json;

namespace ChessClient;

internal sealed record BoardTheme(string Name, Color Light, Color Dark)
{
    public static readonly BoardTheme[] All =
    [
        new("Cổ điển", Color.FromArgb(238,216,180), Color.FromArgb(119,149,86)),
        new("Gỗ óc chó", Color.FromArgb(243,220,189), Color.FromArgb(166,110,74)),
        new("Đêm xanh", Color.FromArgb(169,188,210), Color.FromArgb(56,76,104)),
        new("Đại dương", Color.FromArgb(209,240,240), Color.FromArgb(59,139,157)),
        new("Hoa anh đào", Color.FromArgb(255,229,231), Color.FromArgb(190,122,146)),
        new("Đơn sắc", Color.FromArgb(222,225,228), Color.FromArgb(124,129,135)),
        new("Tím neon", Color.FromArgb(196,234,248), Color.FromArgb(110,83,163)),
        new("Thi đấu", Color.FromArgb(247,245,211), Color.FromArgb(48,110,89))
    ];
}

internal sealed record GameSettings(int Width = 0, int Height = 0, int Theme = 0, int Volume = 55,
    int AnimationMs = 150, bool LegalMoves = true, bool AutoQueen = false)
{
    private static string FileName(string? userId) => Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "NT106Chess", "settings",
        (Guid.TryParse(userId, out var id) ? id.ToString("N") : "default") + ".json");

    public static GameSettings Load(string? userId, GameSettings fallback)
    {
        try
        {
            var s = JsonSerializer.Deserialize<GameSettings>(File.ReadAllText(FileName(userId)));
            if (s != null && (uint)s.Theme < BoardTheme.All.Length && s.Volume is >= 0 and <= 100
                && s.AnimationMs is 0 or 90 or 150 or 250) return s;
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or JsonException) { }
        return fallback;
    }

    public void Save(string? userId)
    {
        string path = FileName(userId);
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        string temp = path + "." + Guid.NewGuid().ToString("N");
        try
        {
            File.WriteAllText(temp, JsonSerializer.Serialize(this));
            File.Move(temp, path, true);
        }
        finally { File.Delete(temp); }
    }
}

internal sealed class SettingsForm : Form
{
    private static readonly int[] Durations = [0, 90, 150, 250];
    public GameSettings Selection { get; private set; }

    public SettingsForm(GameSettings current, Size[] sizes, Size screen)
    {
        SuspendLayout();
        Selection = current;
        Text = "Cài đặt";
        FormBorderStyle = FormBorderStyle.FixedDialog;
        MaximizeBox = MinimizeBox = ShowInTaskbar = false;
        StartPosition = FormStartPosition.CenterParent;
        AutoScaleDimensions = new(96, 96);
        AutoScaleMode = AutoScaleMode.Dpi;
        Font = new("Segoe UI", 10);
        ClientSize = new(520, 465);
        BackColor = Color.FromArgb(38,36,33);
        ForeColor = Color.WhiteSmoke;
        var grid = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 2, Padding = new(22), AutoScroll = true };
        grid.ColumnStyles.Add(new(SizeType.Absolute, 145));
        grid.ColumnStyles.Add(new(SizeType.Percent, 100));
        Controls.Add(grid);
        void Row(string label, Control field)
        {
            int i = grid.RowCount++;
            grid.RowStyles.Add(new(SizeType.AutoSize));
            field.Margin = new(4, 7, 4, 7);
            if (label.Length == 0) { grid.Controls.Add(field, 0, i); grid.SetColumnSpan(field, 2); }
            else
            {
                grid.Controls.Add(new Label { Text = label, AutoSize = true, Anchor = AnchorStyles.Left }, 0, i);
                grid.Controls.Add(field, 1, i);
            }
        }
        ComboBox Choice(string title, string[] options, int selected)
        {
            var box = new ComboBox { DropDownStyle = ComboBoxStyle.DropDownList, Dock = DockStyle.Top,
                FlatStyle = FlatStyle.Flat, BackColor = Color.FromArgb(63,61,56), ForeColor = ForeColor, AccessibleName = title };
            box.Items.AddRange(options);
            box.SelectedIndex = Math.Max(0, selected);
            Row(title, box);
            return box;
        }
        Row("", new Label { Text = "Hiển thị và trải nghiệm", Font = new("Segoe UI", 14, FontStyle.Bold), AutoSize = true });
        var resolution = Choice("Độ phân giải", sizes.Select(s => s.IsEmpty ? $"Toàn màn hình ({screen.Width} × {screen.Height})"
            : $"Cửa sổ {s.Width} × {s.Height}").ToArray(), Array.IndexOf(sizes, new Size(current.Width, current.Height)));
        var theme = Choice("Màu bàn cờ", BoardTheme.All.Select(t => t.Name).ToArray(), current.Theme);
        var preview = new Panel { Dock = DockStyle.Top, Height = 28 };
        preview.Paint += (_, e) =>
        {
            var colors = BoardTheme.All[theme.SelectedIndex];
            using var light = new SolidBrush(colors.Light);
            using var dark = new SolidBrush(colors.Dark);
            for (int i = 0; i < 10; i++) e.Graphics.FillRectangle(i % 2 == 0 ? light : dark,
                i * preview.Width / 10, 0, preview.Width / 10 + 1, preview.Height);
        };
        theme.SelectedIndexChanged += (_, _) => preview.Invalidate();
        Row("Xem trước", preview);
        var speed = Choice("Chuyển động", ["Tắt", "Nhanh (90 ms)", "Vừa (150 ms)", "Chậm (250 ms)"], Array.IndexOf(Durations, current.AnimationMs));
        var volume = new TrackBar { Minimum = 0, Maximum = 100, Value = current.Volume, TickStyle = TickStyle.None,
            AutoSize = false, Height = 30, Dock = DockStyle.Top, AccessibleName = "Âm lượng" };
        Row("Âm lượng", volume);
        var volumeLabel = (Label)grid.GetControlFromPosition(0, grid.RowCount - 1)!;
        void UpdateVolume() => volumeLabel.Text = volume.Value == 0 ? "Tắt âm thanh" : $"Âm lượng {volume.Value}%";
        volume.ValueChanged += (_, _) => UpdateVolume();
        UpdateVolume();
        var legal = new CheckBox { Text = "Hiện các nước đi hợp lệ", Checked = current.LegalMoves, AutoSize = true };
        var queen = new CheckBox { Text = "Tự động phong Hậu", Checked = current.AutoQueen, AutoSize = true };
        Row("", legal);
        Row("", queen);
        var buttons = new FlowLayoutPanel { AutoSize = true, Anchor = AnchorStyles.Right, WrapContents = false };
        Button ActionButton(string title, Color color, DialogResult result)
        {
            var button = new Button { Text = title, DialogResult = result, FlatStyle = FlatStyle.Flat, AutoSize = true,
                BackColor = color, Padding = new(14,4,14,4), Cursor = Cursors.Hand };
            button.FlatAppearance.BorderSize = 0;
            buttons.Controls.Add(button);
            return button;
        }
        CancelButton = ActionButton("Hủy", Color.FromArgb(65,62,58), DialogResult.Cancel);
        var save = ActionButton("Áp dụng", Color.FromArgb(80,126,46), DialogResult.OK);
        AcceptButton = save;
        save.Click += (_, _) =>
        {
            Size size = sizes[resolution.SelectedIndex];
            Selection = new(size.Width, size.Height, theme.SelectedIndex, volume.Value, Durations[speed.SelectedIndex], legal.Checked, queen.Checked);
        };
        Row("", buttons);
        ResumeLayout(true);
    }
}
