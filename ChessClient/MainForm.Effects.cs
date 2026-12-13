using Shared;

namespace ChessClient;

public sealed partial class MainForm
{
    private readonly GameAudio _audio = new();
    private readonly System.Windows.Forms.Timer _animation = new() { Interval = 15 };
    private readonly System.Windows.Forms.Timer _mateSound = new() { Interval = 355 };
    private readonly List<(Button From, Button To, char Piece)> _moving = [];
    private readonly Label _captured = new() { AutoSize = true, ForeColor = Color.Gainsboro, Font = new("Segoe UI Symbol", 11) };
    private string _capturedWhite = "", _capturedBlack = "";
    private long _animationStart;
    private float _progress;
    private Cue _resultSound;

    private void BuildEffects()
    {
        _animation.Tick += (_, _) =>
        {
            float t = (Environment.TickCount64 - _animationStart) / (float)Math.Max(1, _settings.AnimationMs);
            if (t >= 1) { StopAnimation(); return; }
            _progress = t * t * (3 - 2 * t);
            RedrawPath();
        };
        _mateSound.Tick += (_, _) => { _mateSound.Stop(); Play(_resultSound); };
        FormClosed += (_, _) => { _animation.Dispose(); _mateSound.Dispose(); _audio.Dispose(); };
    }

    private void Play(Cue cue) => _audio.Play(cue, _settings.Volume);

    private void ShowResultSound(MatchState state)
    {
        if (state.Status != "finished") return;
        _resultSound = state.WinnerId == null ? Cue.Draw : state.WinnerId == _user?.Id ? Cue.Win : Cue.Loss;
        if (state.EndReason == "Checkmate") { Play(Cue.Mate); _mateSound.Start(); }
        else Play(_resultSound);
    }

    private void TrackCapture(PlayedMove move)
    {
        if (!move.San.Contains('x')) return;
        int target = (move.Uci[3] - '1') * 8 + move.Uci[2] - 'a';
        char piece = char.ToUpperInvariant(_currentBoard[target]);
        int index = "QRBNP".IndexOf(piece == '.' ? 'P' : piece); // en passant
        if (index < 0) return;
        if (move.Ply % 2 == 1) _capturedBlack += "♛♜♝♞♟"[index];
        else _capturedWhite += "♕♖♗♘♙"[index];
        _captured.Text = $"Đã bắt   {_capturedBlack}  {_capturedWhite}";
    }

    private void AnimateMove(PlayedMove move, bool check)
    {
        StopAnimation();
        int from = _lastFromIndex!.Value, to = _lastToIndex!.Value;
        bool castle = char.ToUpperInvariant(_currentBoard[from]) == 'K' && Math.Abs(from - to) == 2;
        if (!move.San.EndsWith('#')) Play(check ? Cue.Check : castle ? Cue.Castle : move.San.Contains('x') ? Cue.Capture : Cue.Move);
        if (_settings.AnimationMs == 0 || _currentBoard[from] == '.') return;
        void Slide(int start, int finish) => _moving.Add((_squares[ScreenToBoardIndex(start)],
            _squares[ScreenToBoardIndex(finish)], _currentBoard[start]));
        Slide(from, to);
        if (castle) Slide(from + (to > from ? 3 : -4), (from + to) / 2);
        _progress = 0;
        _animationStart = Environment.TickCount64;
        _animation.Start();
    }

    private void RedrawPath()
    {
        foreach (var (from, to, _) in _moving) _board.Invalidate(Rectangle.Union(from.Bounds, to.Bounds), true);
    }

    private void StopAnimation()
    {
        _animation.Stop();
        RedrawPath();
        _moving.Clear();
    }

    private void DrawSquarePiece(Graphics g, Button btn, int screenIdx)
    {
        char piece = _currentBoard[ScreenToBoardIndex(screenIdx)];
        if (piece != '.' && !_moving.Any(m => m.To == btn)) DrawPiece(g, btn.ClientRectangle, piece);
        foreach (var (from, to, moving) in _moving)
        {
            var rect = new RectangleF(from.Left + (to.Left - from.Left) * _progress - btn.Left,
                from.Top + (to.Top - from.Top) * _progress - btn.Top, btn.Width, btn.Height);
            if (rect.IntersectsWith(btn.ClientRectangle)) DrawPiece(g, rect, moving);
        }
    }
}
