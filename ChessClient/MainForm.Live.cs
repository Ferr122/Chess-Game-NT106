using Shared;

namespace ChessClient;

public sealed partial class MainForm
{
    private readonly ListBox _liveList = LobbyList();
    private readonly System.Windows.Forms.Timer _liveTimer = new() { Interval = 2000 };
    private LiveGame[] _liveGames = [];
    private bool _loadingLive;
    private string? _watching;
    private LiveForm? _liveForm;

    private async Task RefreshLiveAsync()
    {
        if (_loadingLive || _liveForm != null || _user == null || !_liveList.Visible) return;
        var connection = _connection;
        _loadingLive = true;
        try
        {
            var reply = await RequestAsync("LiveGames", new { });
            if (_connection != connection || IsDisposed || !_liveList.Visible) return;
            if (reply.Ok != true) { Notify(reply.Message ?? "Chưa tải được các ván đang chơi.", true); return; }
            string? selected = _liveList.SelectedIndex < 0 || _liveGames.Length == 0 ? null : _liveGames[_liveList.SelectedIndex].MatchId;
            int top = _liveList.TopIndex;
            _liveGames = reply.Read<LiveGame[]>();
            _liveList.BeginUpdate();
            _liveList.Items.Clear();
            foreach (var g in _liveGames)
                _liveList.Items.Add($"{MatchMode.Title(g.Mode)}    ♔ {g.White} ({g.WhiteElo})  {LiveForm.Clock(g, true)}     ♚ {g.Black} ({g.BlackElo})  {LiveForm.Clock(g, false)}    •    {g.Viewers} người xem");
            if (_liveGames.Length == 0) _liveList.Items.Add("Chưa có ván xếp hạng hoặc giải trí nào đang diễn ra.");
            else _liveList.SelectedIndex = Math.Max(0, Array.FindIndex(_liveGames, g => g.MatchId == selected));
            if (top >= 0 && top < _liveList.Items.Count) _liveList.TopIndex = top;
            _liveList.EndUpdate();
        }
        catch (Exception e) when (e is IOException or OperationCanceledException or TimeoutException or ObjectDisposedException)
        { if (!IsDisposed && _liveList.Visible) Notify("Chưa tải được danh sách ván cờ.", true); }
        finally { _loadingLive = false; }
    }

    private async Task WatchAsync()
    {
        int index = _liveList.SelectedIndex;
        if (index < 0 || index >= _liveGames.Length) { Notify("Hãy chọn một ván đang diễn ra."); return; }
        var connection = _connection;
        using var dialog = new LiveForm(Palette);
        _liveForm = dialog;
        _watching = _liveGames[index].MatchId;
        bool joined = false;
        try
        {
            var reply = await RequestAsync("Watch", new MatchRequest(_watching));
            if (reply.Ok != true) { Notify(reply.Message ?? "Không xem được ván này.", true); return; }
            joined = true;
            if (connection != _connection || !_lobbyView.Visible || dialog.IsDisposed) return;
            dialog.Display(reply.Read<LivePosition>());
            dialog.ShowDialog(this);
        }
        finally
        {
            _watching = null;
            _liveForm = null;
            if (joined && _connection == connection && connection?.IsConnected == true)
                await RequestAsync("StopWatching", new { });
            await RefreshLiveAsync();
        }
    }
}
