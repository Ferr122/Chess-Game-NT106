using System.Runtime.CompilerServices;
using System.Threading.Channels;

namespace ChessSever.Networking;

public sealed class BoundedOutbox(int maxMessages, int maxBytes)
{
    private readonly object _gate = new();
    private readonly Channel<byte[]> _channel = Channel.CreateBounded<byte[]>(new BoundedChannelOptions(maxMessages)
    {
        SingleReader = true, FullMode = BoundedChannelFullMode.Wait,
        AllowSynchronousContinuations = false
    });
    private int _bytes;
    public int QueuedBytes => Volatile.Read(ref _bytes);

    public bool TryQueue(byte[] frame)
    {
        lock (_gate)
        {
            if (frame.Length > maxBytes - _bytes) return false;
            _bytes += frame.Length;
            if (_channel.Writer.TryWrite(frame)) return true;
            _bytes -= frame.Length;
            return false;
        }
    }

    public async IAsyncEnumerable<byte[]> ReadAllAsync([EnumeratorCancellation] CancellationToken ct)
    {
        await foreach (byte[] frame in _channel.Reader.ReadAllAsync(ct))
        {
            lock (_gate) _bytes -= frame.Length;
            yield return frame;
        }
    }

    public void Complete() => _channel.Writer.TryComplete();
}
