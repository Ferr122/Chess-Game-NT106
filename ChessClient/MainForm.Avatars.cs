using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using Shared;

namespace ChessClient;

public sealed partial class MainForm
{
    private readonly AvatarTile _myAvatar = new(80), _topAvatar = new(48), _bottomAvatar = new(48);
    private readonly Dictionary<string, Task<Bitmap?>> _photos = [];
    private readonly SemaphoreSlim _downloads = new(3);
    private Form? _editor;

    private Task<Bitmap?> PhotoAsync(string key)
    {
        if (!_photos.TryGetValue(key, out var task)) _photos[key] = task = DownloadAsync();
        return task;

        async Task<Bitmap?> DownloadAsync()
        {
            var connection = _connection;
            await _downloads.WaitAsync();
            try
            {
                if (connection == null || connection != _connection) return null;
                var reply = await connection.RequestAsync("AvatarPhoto", key);
                if (reply.Ok != true || connection != _connection || IsDisposed) return null;
                using var stream = new MemoryStream(reply.Read<AvatarUpload>().Photo);
                using var img = Image.FromStream(stream);
                return new Bitmap(img);
            }
            catch (Exception ex) when (ex is IOException or TimeoutException or OperationCanceledException or ArgumentException
                or System.Net.Sockets.SocketException or ObjectDisposedException or OutOfMemoryException) { return null; }
            finally { _downloads.Release(); }
        }
    }

    private void ClearPhotos()
    {
        foreach (var task in _photos.Values) if (task.IsCompletedSuccessfully) task.Result?.Dispose();
        _photos.Clear();
    }

    private sealed class AvatarTile : Label
    {
        public string? Key { get; private set; }
        public string? Username { get; private set; }
        public AvatarTile(int size)
        {
            AutoSize = false;
            Size = new(size, size);
            BackColor = CardDark;
            ForeColor = Color.WhiteSmoke;
            Font = new("Segoe UI Symbol", size * .43f);
            Anchor = AnchorStyles.Left;
            TextAlign = ContentAlignment.MiddleCenter;
            BackgroundImageLayout = ImageLayout.Zoom;
            Margin = new(0, 0, 12, 0);
            DoubleBuffered = true;
        }

        public async void Set(MainForm main, string key, string? username = null)
        {
            Username = username;
            if (Key == key && (!Avatars.IsPhoto(key) || BackgroundImage != null)) return;
            Key = key;
            BackgroundImage = null;
            Text = Avatars.Pieces.Contains(key) ? key : "♞";
            if (!Avatars.IsPhoto(key)) return;
            var image = await main.PhotoAsync(key);
            if (IsDisposed || Key != key || image == null) return;
            Text = "";
            BackgroundImage = image;
        }
    }

    private void SetPlayer(AvatarTile tile, PlayerInfo player) =>
        tile.Set(this, player.Avatar, player.UserId == "computer" ? null : player.Username);

    private void DrawLeader(object? sender, DrawItemEventArgs e)
    {
        if (e.Index < 0 || e.Index >= _leaders.Items.Count) return;
        e.DrawBackground();
        var area = e.Bounds;
        if (_leaders.Items[e.Index] is not Standing row)
        {
            TextRenderer.DrawText(e.Graphics, _leaders.Items[e.Index]?.ToString(), e.Font, area, Color.Silver);
            return;
        }
        int size = area.Height - 6;
        var tile = new Rectangle(area.X + 3, area.Y + 3, size, size);
        bool custom = Avatars.IsPhoto(row.Avatar);
        var photo = custom ? PhotoAsync(row.Avatar) : null;
        if (photo is { IsCompletedSuccessfully: true, Result: { } image }) e.Graphics.DrawImage(image, tile);
        else
        {
            if (photo is { IsCompleted: false }) RedrawWhenLoaded(photo);
            using var font = new Font("Segoe UI Symbol", 16);
            TextRenderer.DrawText(e.Graphics, custom ? "♞" : row.Avatar, font, tile, Color.WhiteSmoke,
                TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter);
        }
        area.X += size + 14;
        area.Width -= size + 14;
        TextRenderer.DrawText(e.Graphics, $"{row.Elo} điểm Elo     {row.Username}     {row.Wins} thắng  •  {row.Draws} hòa  •  {row.Losses} thua",
            e.Font, area, Color.WhiteSmoke, TextFormatFlags.VerticalCenter | TextFormatFlags.SingleLine | TextFormatFlags.EndEllipsis);

        async void RedrawWhenLoaded(Task<Bitmap?> task)
        {
            if (await task != null && !_leaders.IsDisposed) _leaders.Invalidate();
        }
    }

    private static byte[] CropPhoto(string path)
    {
        if (new FileInfo(path).Length > 20 * 1024 * 1024) throw new ArgumentException("Chọn ảnh dưới 20 MB.");
        using var source = Image.FromFile(path);
        if ((source.RawFormat.Guid != ImageFormat.Jpeg.Guid && source.RawFormat.Guid != ImageFormat.Png.Guid)
            || (long)source.Width * source.Height > 50_000_000) throw new ArgumentException("Chọn ảnh JPG hoặc PNG tối đa 50 megapixel.");
        if (source.PropertyIdList.Contains(0x112) && source.GetPropertyItem(0x112)?.Value is { Length: > 0 } orientation)
            source.RotateFlip(orientation[0] switch { 3 => RotateFlipType.Rotate180FlipNone, 6 => RotateFlipType.Rotate90FlipNone,
                8 => RotateFlipType.Rotate270FlipNone, _ => RotateFlipType.RotateNoneFlipNone });
        using var square = new Bitmap(Avatars.Size, Avatars.Size);
        using (var g = Graphics.FromImage(square))
        {
            int side = Math.Min(source.Width, source.Height);
            g.Clear(CardDark);
            g.InterpolationMode = InterpolationMode.HighQualityBicubic;
            g.DrawImage(source, new Rectangle(0, 0, square.Width, square.Height), (source.Width - side) / 2,
                (source.Height - side) / 2, side, side, GraphicsUnit.Pixel);
        }
        var jpeg = ImageCodecInfo.GetImageEncoders().Single(c => c.FormatID == ImageFormat.Jpeg.Guid);
        for (long quality = 90; quality >= 30; quality -= 10)
        {
            using var stream = new MemoryStream();
            using var options = new EncoderParameters(1);
            options.Param[0] = new EncoderParameter(System.Drawing.Imaging.Encoder.Quality, quality);
            square.Save(stream, jpeg, options);
            if (stream.Length <= Avatars.MaxBytes) return stream.ToArray();
        }
        throw new ArgumentException("Không thể nén ảnh này. Hãy thử ảnh khác.");
    }

    private async Task EditAvatarAsync()
    {
        if (_user == null || _editor != null || !_lobbyView.Visible) return;
        using var dialog = new Form { Text = "Đổi ảnh đại diện", AutoSize = true, AutoSizeMode = AutoSizeMode.GrowAndShrink,
            FormBorderStyle = FormBorderStyle.FixedDialog, BackColor = BgDark, Font = Font, MinimizeBox = false,
            AutoScaleDimensions = new(96, 96), AutoScaleMode = AutoScaleMode.Dpi,
            MaximizeBox = false, StartPosition = FormStartPosition.CenterParent };
        _editor = dialog;
        var stack = new FlowLayoutPanel { AutoSize = true, FlowDirection = FlowDirection.TopDown, Padding = new(18), WrapContents = false };
        dialog.Controls.Add(stack);
        var preview = new AvatarTile(128) { Anchor = AnchorStyles.None, Margin = new(6), Size = LogicalToDeviceUnits(new Size(128, 128)) };
        preview.Set(this, _myAvatar.Key ?? _user.Avatar);
        var pieces = new FlowLayoutPanel { AutoSize = true, WrapContents = false };
        var save = SocialButton("Lưu ảnh", true);
        save.Enabled = false;
        save.DialogResult = DialogResult.OK;
        object? choice = null;
        Bitmap? image = null;
        foreach (var piece in Avatars.Pieces)
        {
            var option = SocialButton(piece);
            option.Font = new("Segoe UI Symbol", 16);
            option.Click += (_, _) => { choice = piece; preview.Set(this, piece); save.Enabled = true; };
            pieces.Controls.Add(option);
        }
        var upload = SocialButton("Chọn ảnh JPG / PNG…");
        upload.Click += (_, _) =>
        {
            using var file = new OpenFileDialog { Filter = "Hình ảnh|*.jpg;*.jpeg;*.png", Title = "Chọn ảnh đại diện" };
            if (file.ShowDialog(dialog) != DialogResult.OK || dialog.IsDisposed) return;
            try
            {
                var bytes = CropPhoto(file.FileName);
                using var stream = new MemoryStream(bytes);
                using var decoded = Image.FromStream(stream);
                preview.Set(this, "");
                image?.Dispose();
                preview.BackgroundImage = image = new Bitmap(decoded);
                preview.Text = "";
                choice = new AvatarUpload(bytes);
                save.Enabled = true;
            }
            catch (Exception ex) when (ex is IOException or ArgumentException or UnauthorizedAccessException or OutOfMemoryException
                or System.Runtime.InteropServices.ExternalException)
            { MessageBox.Show(dialog, ex is ArgumentException ? ex.Message : "Không đọc được ảnh. Hãy chọn ảnh khác."); }
        };
        var buttons = new FlowLayoutPanel { AutoSize = true, Anchor = AnchorStyles.None };
        buttons.Controls.AddRange([upload, save]);
        stack.Controls.AddRange([preview, pieces, buttons]);
        try
        {
            if (dialog.ShowDialog((Form?)_profile ?? this) == DialogResult.OK && choice != null && _lobbyView.Visible)
                await LoadLobbyAsync(choice);
        }
        finally { image?.Dispose(); _editor = null; }
    }
}
