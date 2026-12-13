using System.Media;

namespace ChessClient;

internal enum Cue { Move, Capture, Castle, Check, Mate, Win, Loss, Draw, Match, Offline, Online }

internal sealed class GameAudio : IDisposable
{
    private readonly Dictionary<Cue, SoundPlayer> _players = [];
    private int _volume;

    public void Play(Cue cue, int volume)
    {
        if (_volume != volume) { Dispose(); _volume = volume; }
        if (volume == 0) return;
        try
        {
            if (!_players.TryGetValue(cue, out var player))
            {
                var wave = Synthesize(cue, volume);
                _players[cue] = player = new SoundPlayer(wave);
                player.Load();
            }
            player.Play();
        }
        catch (Exception e) when (e is InvalidOperationException or IOException or TimeoutException) { }
    }

    private static MemoryStream Synthesize(Cue cue, int volume)
    {
        (int lengthMs, int[] notes) = cue switch
        {
            Cue.Move => (76, new[] { 420 }), Cue.Capture => (65, new[] { 295, 170 }),
            Cue.Castle => (90, new[] { 350, 480 }), Cue.Check => (110, new[] { 880, 660 }),
            Cue.Mate => (115, new[] { 784, 523, 392 }), Cue.Win => (135, new[] { 523, 659, 784, 1047 }),
            Cue.Loss => (170, new[] { 392, 330, 262 }), Cue.Draw => (160, new[] { 440, 494, 440 }),
            Cue.Match => (120, new[] { 587, 880 }), Cue.Offline => (130, new[] { 440, 294 }),
            _ => (110, new[] { 392, 587, 784 })
        };
        const int rate = 24000;
        int samples = rate * lengthMs / 1000, bytes = samples * notes.Length * 2;
        var wave = new MemoryStream(44 + bytes);
        using var writer = new BinaryWriter(wave, System.Text.Encoding.ASCII, leaveOpen: true);
        writer.Write("RIFF"u8); writer.Write(36 + bytes); writer.Write("WAVEfmt "u8);
        writer.Write(16); writer.Write((short)1); writer.Write((short)1); writer.Write(rate);
        writer.Write(rate * 2); writer.Write((short)2); writer.Write((short)16);
        writer.Write("data"u8); writer.Write(bytes);
        foreach (int hz in notes)
        for (int i = 0; i < samples; i++)
        {
            double phase = Math.Tau * hz * i / rate;
            double envelope = Math.Min(1, i / 60.0) * Math.Exp(-5.0 * i / samples) * Math.Min(1, (samples - i) / 80.0);
            double tone = Math.Sin(phase) + 0.3 * Math.Sin(2.02 * phase) + 0.12 * Math.Sin(3.1 * phase);
            writer.Write((short)(volume * 150 * envelope * tone));
        }
        wave.Position = 0;
        return wave;
    }

    public void Dispose()
    {
        foreach (var player in _players.Values) { player.Stream?.Dispose(); player.Dispose(); }
        _players.Clear();
    }
}
