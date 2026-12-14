using Shared;
using Shared.Networking;

namespace ChessClient;

public sealed class PasswordResetForm : Form
{
    private readonly TextBox _email = new() { Width = 330, Name = "txtResetEmail" };
    private readonly TextBox _code = new() { Width = 150, MaxLength = 6, Name = "txtResetCode", PlaceholderText = "6 chữ số" };
    private readonly TextBox _password = new() { Width = 330, UseSystemPasswordChar = true, Name = "txtNewPassword" };
    private readonly TextBox _confirm = new() { Width = 330, UseSystemPasswordChar = true, Name = "txtConfirmPassword" };
    private readonly Label _notice = new() { AutoSize = true, MaximumSize = new(420, 0), Text = "Nhập email đã đăng ký để nhận mã." };
    private readonly Button _send = new() { Text = "Gửi mã", AutoSize = true };
    private readonly Button _reset = new() { Text = "Đặt lại mật khẩu", AutoSize = true, Enabled = false };
    private readonly System.Windows.Forms.Timer _timer = new() { Interval = 1000 };
    private readonly ChessConnection _connection;
    private string? _resetId;
    private DateTimeOffset _nextSend;
    private bool _busy;

    public PasswordResetForm(ChessConnection connection, string email)
    {
        _connection = connection;
        _email.Text = email;
        Text = "Đặt lại mật khẩu";
        AutoScaleMode = AutoScaleMode.Dpi;
        AutoScaleDimensions = new(96, 96);
        ClientSize = new(480, 520);
        BackColor = Color.FromArgb(48,46,43);
        ForeColor = Color.WhiteSmoke;
        Font = new Font("Segoe UI", 10);
        FormBorderStyle = FormBorderStyle.FixedDialog;
        MaximizeBox = false;
        MinimizeBox = false;
        StartPosition = FormStartPosition.CenterParent;
        var layout = new TableLayoutPanel { Dock = DockStyle.Fill, Padding = new(20), ColumnCount = 1, AutoScroll = true };
        foreach (var control in new Control[]
        {
            new Label { Text = "Email", AutoSize = true }, _email, _send,
            new Label { Text = "Mã trong thư (có hiệu lực 5 phút)", AutoSize = true }, _code,
            new Label { Text = "Mật khẩu mới (8-128 ký tự, có chữ và số)", AutoSize = true }, _password,
            new Label { Text = "Nhập lại mật khẩu", AutoSize = true }, _confirm, _reset, _notice
        })
        {
            if (control is TextBox or Button)
            {
                control.BackColor = control is Button ? Color.FromArgb(74,115,39) : Color.FromArgb(38,36,33);
                control.ForeColor = Color.White;
                if (control is TextBox) control.Dock = DockStyle.Top;
            }
            layout.Controls.Add(control);
        }
        Controls.Add(layout);
        _send.Click += async (_, _) => await RunAsync(async () =>
        {
            var reply = await _connection.RequestAsync("RequestPasswordReset", new ResetCodeRequest(_email.Text));
            _notice.Text = reply.Message;
            if (reply.Ok == true)
            {
                var receipt = reply.Read<ResetCodeReceipt>();
                _resetId = receipt.ResetId;
                _nextSend = DateTimeOffset.UtcNow.AddSeconds(receipt.ResendAfterSeconds);
                _email.ReadOnly = true;
                _code.Clear();
            }
        });
        _reset.Click += async (_, _) => await RunAsync(async () =>
        {
            if (_password.Text != _confirm.Text) { _notice.Text = "Hai mật khẩu chưa trùng nhau."; return; }
            var reply = await _connection.RequestAsync("ResetPassword",
                new ResetPasswordRequest(_resetId!, _code.Text.Trim(), _password.Text));
            _notice.Text = reply.Message;
            if (reply.Ok == true)
            {
                _resetId = null;
                _password.Clear(); _confirm.Clear(); _code.Clear();
                _email.ReadOnly = false;
            }
        });
        _timer.Tick += (_, _) => RefreshButtons();
        _timer.Start();
    }

    private async Task RunAsync(Func<Task> action)
    {
        if (_busy) return;
        _busy = true;
        RefreshButtons();
        try { await action(); }
        catch (Exception ex) when (ex is IOException or TimeoutException or OperationCanceledException)
        { _notice.Text = ex.Message; }
        finally { _busy = false; RefreshButtons(); }
    }

    private void RefreshButtons()
    {
        int remaining = Math.Max(0, (int)Math.Ceiling((_nextSend - DateTimeOffset.UtcNow).TotalSeconds));
        _send.Enabled = !_busy && remaining == 0;
        _send.BackColor = _send.Enabled ? Color.FromArgb(74,115,39) : Color.FromArgb(195,205,183);
        _send.Text = remaining > 0 ? $"Gửi lại sau {remaining}s" : "Gửi mã";
        _reset.Enabled = !_busy && _resetId is not null;
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing) _timer.Dispose();
        base.Dispose(disposing);
    }
}
