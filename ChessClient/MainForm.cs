using System.Drawing;
using System.Net.Sockets;
using System.Security.Authentication;
using Shared;
using Shared.Networking;
using Shared.Protocol;

namespace ChessClient;

public sealed class MainForm : Form
{
    private readonly TextBox _host = new() { Text = "127.0.0.1", Width = 130, Name = "txtHost" };
    private readonly NumericUpDown _port = new() { Minimum = 1, Maximum = 65535, Value = 9000, Width = 75 };
    private readonly CheckBox _tls = new() { Text = "TLS", AutoSize = true };
    private readonly TextBox _pin = new() { Width = 420, PlaceholderText = "SHA-256 chứng chỉ demo (để trống với chứng chỉ được tin cậy)" };
    private readonly TextBox _username = new() { Width = 140, Name = "txtUsername", PlaceholderText = "Tên đăng nhập" };
    private readonly TextBox _password = new() { Width = 150, UseSystemPasswordChar = true, Name = "txtPassword", PlaceholderText = "Mật khẩu" };
    private readonly TextBox _email = new() { Width = 220, Name = "txtEmail", PlaceholderText = "Email khi đăng ký" };
    private readonly Label _status = new() { AutoSize = true, Text = "Chưa kết nối", Padding = new(4, 8, 4, 8) };
    private readonly Label _gameStatus = new() { AutoSize = true, Text = "Đăng nhập rồi bấm Tìm trận.", Padding = new(4, 8, 4, 8) };
    private readonly TextBox _from = new() { Width = 50, Text = "e2", Name = "txtFrom" };
    private readonly TextBox _to = new() { Width = 50, Text = "e4", Name = "txtTo" };
    private readonly TextBox _chat = new() { Width = 400, MaxLength = 500, PlaceholderText = "Tin nhắn trong phòng", Name = "txtChat" };
    private readonly ListBox _messages = new() { Dock = DockStyle.Fill, Name = "lstMessages", HorizontalScrollbar = true };
    private readonly TableLayoutPanel _board = new() { ColumnCount = 8, RowCount = 8, Dock = DockStyle.Fill, Margin = new(0) };
    private readonly Button[] _squares = new Button[64];
    private readonly List<Button> _actions = [];
    private ChessConnection? _connection;
    private MatchState? _match;
    private UserInfo? _user;
    private bool _busy;
    private string? _selectedSquare;

    public MainForm()
    {
        Text = "Online Chess NT106 — Client kiểm thử";
        Size = new(1100, 850);
        MinimumSize = new(960, 760);
        StartPosition = FormStartPosition.CenterScreen;
        Font = new Font("Segoe UI", 10);
        var root = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 1, RowCount = 7, Padding = new(12) };
        root.RowStyles.Add(new(SizeType.AutoSize));
        root.RowStyles.Add(new(SizeType.AutoSize));
        root.RowStyles.Add(new(SizeType.AutoSize));
        root.RowStyles.Add(new(SizeType.AutoSize));
        root.RowStyles.Add(new(SizeType.AutoSize));
        root.RowStyles.Add(new(SizeType.Percent, 100));
        root.RowStyles.Add(new(SizeType.Absolute, 130));
        var connect = Row();
        connect.Controls.AddRange([_host, _port, _tls,
            ActionButton("Kết nối", ConnectAsync), ActionButton("Ngắt kết nối", DisconnectAsync)]);
        var tlsRow = Row();
        tlsRow.Controls.AddRange([new Label { Text = "Chứng chỉ:", AutoSize = true, Padding = new(0, 5, 0, 0) }, _pin, _status]);
        var account = Row();
        account.Controls.AddRange([_username, _password, _email,
            ActionButton("Đăng ký", RegisterAsync), ActionButton("Đăng nhập", LoginAsync),
            ActionButton("Quên mật khẩu", ResetAsync)]);
        var commands = Row();
        commands.Controls.AddRange([
            ActionButton("Tìm trận", () => RequestAsync("FindMatch", new { })),
            ActionButton("Hủy tìm", () => RequestAsync("CancelMatch", new { })),
            ActionButton("Sẵn sàng", () => MatchCommandAsync("Ready")),
            ActionButton("Đồng bộ lại", () => MatchCommandAsync("GetState")),
            ActionButton("Đầu hàng / Rời trận", () => MatchCommandAsync("Resign"))]);
        var moves = Row();
        moves.Controls.AddRange([new Label { Text = "Từ / đến:", AutoSize = true, Padding = new(0, 5, 0, 0) },
            _from, _to, ActionButton("Đi quân", MoveAsync), _gameStatus]);
        var middle = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 2, RowCount = 1 };
        middle.ColumnStyles.Add(new(SizeType.Percent, 60));
        middle.ColumnStyles.Add(new(SizeType.Percent, 40));
        BuildBoard();
        middle.Controls.Add(_board, 0, 0);
        middle.Controls.Add(new Label
        {
            Dock = DockStyle.Fill, Padding = new(16),
            Text = "Bản kiểm thử server/TCP\n\n"
                + "1. Mở hai client, đăng ký hai tài khoản.\n"
                + "2. Cả hai đăng nhập và Tìm trận.\n"
                + "3. Cả hai bấm Sẵn sàng.\n"
                + "4. Đi theo nước demo được gợi ý.\n\n"
                + "ScriptedDemo chỉ hỗ trợ một chuỗi khai cuộc để thử đồng bộ mạng. "
                + "Module luật cờ đầy đủ sẽ được nhóm tích hợp sau.\n\n"
                + "Bấm quân ở ô nguồn rồi ô đích để điền tọa độ; bấm Đi quân để gửi."
        }, 1, 0);
        var chatArea = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 1, RowCount = 2 };
        chatArea.RowStyles.Add(new(SizeType.AutoSize));
        chatArea.RowStyles.Add(new(SizeType.Percent, 100));
        var chatRow = Row();
        chatRow.Controls.AddRange([_chat, ActionButton("Gửi chat", SendChatAsync)]);
        chatArea.Controls.Add(chatRow, 0, 0);
        chatArea.Controls.Add(_messages, 0, 1);
        root.Controls.Add(connect, 0, 0);
        root.Controls.Add(tlsRow, 0, 1);
        root.Controls.Add(account, 0, 2);
        root.Controls.Add(commands, 0, 3);
        root.Controls.Add(moves, 0, 4);
        root.Controls.Add(middle, 0, 5);
        root.Controls.Add(chatArea, 0, 6);
        Controls.Add(root);
        ApplyBoard(new string('.', 64));
        FormClosing += OnClosing;
    }

    private static FlowLayoutPanel Row() => new()
    {
        Dock = DockStyle.Fill, AutoSize = true, WrapContents = true, Margin = new(0, 3, 0, 3)
    };

    private Button ActionButton(string text, Func<Task> action)
    {
        var button = new Button { Text = text, AutoSize = true, Padding = new(4, 0, 4, 0) };
        button.Click += async (_, _) =>
        {
            if (_busy) return;
            _busy = true;
            foreach (var item in _actions) item.Enabled = false;
            try { await action(); }
            catch (Exception ex) when (ex is IOException or SocketException or AuthenticationException
                or TimeoutException or OperationCanceledException or ArgumentException)
            { AddMessage(ex is AuthenticationException ? "Không xác thực được chứng chỉ máy chủ." : ex.Message); }
            finally
            {
                _busy = false;
                foreach (var item in _actions) item.Enabled = true;
            }
        };
        _actions.Add(button);
        return button;
    }

    private async Task ConnectAsync()
    {
        await DisconnectAsync();
        _status.Text = "Đang kết nối…";
        var connection = await ChessConnection.ConnectAsync(_host.Text.Trim(), (int)_port.Value,
            _tls.Checked, CancellationToken.None, _pin.Text.Trim());
        _connection = connection;
        connection.EventReceived += packet => Ui(() => HandleEvent(packet));
        connection.Disconnected += reason => Ui(() =>
        {
            if (_connection != connection) return;
            _status.Text = reason;
            _user = null;
            AddMessage(reason);
        });
        _status.Text = "Đã kết nối";
        connection.Start();
    }

    private async Task DisconnectAsync()
    {
        var old = _connection;
        _connection = null;
        if (old is not null) await old.DisposeAsync();
        _user = null; _match = null;
        _status.Text = "Chưa kết nối";
        _gameStatus.Text = "Đăng nhập rồi bấm Tìm trận.";
        ApplyBoard(new string('.', 64));
    }

    private async Task RegisterAsync() => await RequestAsync("Register",
        new RegisterRequest(_username.Text, _email.Text, _password.Text));

    private async Task LoginAsync()
    {
        Packet packet = await RequestAsync("Login", new LoginRequest(_username.Text, _password.Text));
        if (packet.Ok == true)
        {
            _user = packet.Read<UserInfo>();
            _status.Text = $"Đã đăng nhập: {_user.Username}";
            _password.Clear();
        }
    }

    private Task ResetAsync()
    {
        if (_connection?.IsConnected != true) throw new IOException("Kết nối máy chủ trước khi đặt lại mật khẩu.");
        using var dialog = new PasswordResetForm(_connection, _email.Text);
        dialog.ShowDialog(this);
        return Task.CompletedTask;
    }

    private async Task MatchCommandAsync(string type)
    {
        if (_match is null) throw new IOException("Bạn chưa được ghép trận.");
        var reply = await RequestAsync(type, new MatchRequest(_match.MatchId));
        if (reply.Ok == true) ApplyState(reply.Read<MatchState>());
    }

    private async Task MoveAsync()
    {
        if (_match is null) throw new IOException("Bạn chưa được ghép trận.");
        await RequestAsync("Move", new MoveRequest(_match.MatchId, _match.Version, _from.Text.Trim(), _to.Text.Trim()));
    }

    private async Task SendChatAsync()
    {
        if (_match is null) throw new IOException("Bạn chưa được ghép trận.");
        var reply = await RequestAsync("Chat", new ChatRequest(_match.MatchId, _chat.Text));
        if (reply.Ok == true) _chat.Clear();
    }

    private async Task<Packet> RequestAsync<T>(string type, T data)
    {
        if (_connection?.IsConnected != true) throw new IOException("Chưa kết nối máy chủ.");
        Packet reply = await _connection.RequestAsync(type, data);
        AddMessage($"{type}: {reply.Message} ({reply.Code})");
        return reply;
    }

    private void HandleEvent(Packet packet)
    {
        switch (packet.Type)
        {
            case "Hello":
                var hello = packet.Read<ServerHello>();
                AddMessage($"Kết nối: {hello.RulesMode}; email: {hello.MailMode}; TLS: {hello.Tls}");
                break;
            case "MatchFound": case "ReadyChanged": case "MatchStarted": case "MoveApplied": case "MatchEnded":
                ApplyState(packet.Read<MatchState>());
                AddMessage(packet.Type + (_match?.EndReason is { } reason ? $": {reason}" : ""));
                break;
            case "ChatReceived":
                var data = packet.Data;
                AddMessage($"{data.GetProperty("sender").GetProperty("username").GetString()}: {data.GetProperty("text").GetString()}");
                break;
            default:
                if (packet.Data.TryGetProperty("message", out var message)) AddMessage(message.GetString() ?? packet.Type);
                else AddMessage(packet.Type);
                break;
        }
    }

    private void ApplyState(MatchState state)
    {
        if (_match?.MatchId == state.MatchId && state.Version < _match.Version) return;
        _match = state;
        ApplyBoard(state.Board);
        string color = _user?.Id == state.White.UserId ? "trắng" : "đen";
        _gameStatus.Text = $"Bạn: {color} | {state.Status} | lượt: {state.SideToMove} | v{state.Version}"
            + (state.NextDemoMove is { } move ? $" | demo: {move}" : "");
        if (state.NextDemoMove is { Length: 4 } next)
        {
            _from.Text = next[..2];
            _to.Text = next[2..];
        }
    }

    private void BuildBoard()
    {
        for (int i = 0; i < 8; i++)
        {
            _board.ColumnStyles.Add(new(SizeType.Percent, 12.5f));
            _board.RowStyles.Add(new(SizeType.Percent, 12.5f));
        }
        for (int rank = 7; rank >= 0; rank--)
        for (int file = 0; file < 8; file++)
        {
            string square = $"{(char)('a' + file)}{rank + 1}";
            var button = new Button
            {
                Dock = DockStyle.Fill, Margin = new(0), FlatStyle = FlatStyle.Flat,
                BackColor = (file + rank) % 2 == 0 ? Color.FromArgb(160, 187, 168) : Color.FromArgb(238, 238, 216),
                Font = new Font("Segoe UI Symbol", 23), Name = "square_" + square,
                AccessibleName = square
            };
            button.Click += (_, _) =>
            {
                if (_selectedSquare is null) { _selectedSquare = square; _from.Text = square; }
                else { _from.Text = _selectedSquare; _to.Text = square; _selectedSquare = null; }
            };
            _squares[rank * 8 + file] = button;
            _board.Controls.Add(button, file, 7 - rank);
        }
    }

    private void ApplyBoard(string board)
    {
        const string pieces = "KQRBNPkqrbnp";
        const string symbols = "♔♕♖♗♘♙♚♛♜♝♞♟";
        if (board.Length != 64) return;
        for (int i = 0; i < 64; i++)
        {
            int index = pieces.IndexOf(board[i]);
            _squares[i].Text = index >= 0 ? symbols[index].ToString() : "";
        }
    }

    private void AddMessage(string message)
    {
        if (_messages.Items.Count >= 200) _messages.Items.RemoveAt(0);
        _messages.Items.Add($"{DateTime.Now:HH:mm:ss} {message}");
        _messages.TopIndex = _messages.Items.Count - 1;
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
