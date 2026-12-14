using System.Buffers.Binary;
using System.Net.Sockets;
using System.Text;
using System.Text.Json;
using ChessSever;
using ChessSever.Networking;
using Shared.Protocol;

namespace Chess.Tests;

internal static class ProtocolTests
{
    public static async Task CodecAsync()
    {
        byte[] first = PacketCodec.Encode(Packet.Request("Chat", new { text = "Tiếng Việt ♟\nDòng thứ hai" }));
        byte[] second = PacketCodec.Encode(Packet.Request("Ping", new { }));
        using var stream = new FragmentedStream([.. first, .. second]);
        Packet one = (await PacketCodec.ReadAsync(stream, CancellationToken.None))!;
        Check.That(one.Data.GetProperty("text").GetString() == "Tiếng Việt ♟\nDòng thứ hai", "UTF-8 roundtrip failed");
        Check.That((await PacketCodec.ReadAsync(stream, CancellationToken.None))?.Type == "Ping", "Coalesced frames failed");
        Check.That(await PacketCodec.ReadAsync(stream, CancellationToken.None) is null, "EOF should be normal");
        using var truncated = new MemoryStream(first[..^1]);
        await Check.ThrowsAsync<EndOfStreamException>(async () => await PacketCodec.ReadAsync(truncated, CancellationToken.None));
        var header = new byte[4];
        BinaryPrimitives.WriteUInt32BigEndian(header, PacketCodec.MaxBodyBytes + 1u);
        using var oversized = new MemoryStream(header);
        await Check.ThrowsAsync<InvalidDataException>(async () => await PacketCodec.ReadAsync(oversized, CancellationToken.None));
        using var malformed = new MemoryStream([0, 0, 0, 1, (byte)'{']);
        await Check.ThrowsAsync<JsonException>(async () => await PacketCodec.ReadAsync(malformed, CancellationToken.None));
    }

    public static async Task OutboxAsync()
    {
        var countBound = new BoundedOutbox(2, 100);
        Check.That(countBound.TryQueue([1]) && countBound.TryQueue([2]), "Queue should accept two messages");
        Check.That(!countBound.TryQueue([3]), "Full queue must reject, not drop old messages");
        countBound.Complete();
        var output = new List<int>();
        await foreach (var bytes in countBound.ReadAllAsync(CancellationToken.None)) output.Add(bytes[0]);
        Check.That(output.SequenceEqual(new[] { 1, 2 }) && countBound.QueuedBytes == 0, "FIFO/accounting failed");
        var byteBound = new BoundedOutbox(10, 5);
        Check.That(byteBound.TryQueue(new byte[4]) && !byteBound.TryQueue(new byte[2]), "Byte bound failed");
        byteBound.Complete();
    }

    public static async Task TcpBurstAndMalformedAsync()
    {
        await using var fixture = new ServerFixture(new ServerOptions
        {
            Port = 0, FrameTimeout = TimeSpan.FromMilliseconds(250)
        });
        int port = await fixture.Port;
        using var raw = new TcpClient();
        await raw.ConnectAsync("127.0.0.1", port);
        var stream = raw.GetStream();
        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(8));
        Check.That((await PacketCodec.ReadAsync(stream, timeout.Token))?.Type == "Hello", "Missing hello");
        byte[] fragmented = PacketCodec.Encode(Packet.Request("Hello", new { }, "fragmented"));
        foreach (byte part in fragmented) await stream.WriteAsync(new byte[] { part }, timeout.Token);
        Check.Ok((await PacketCodec.ReadAsync(stream, timeout.Token))!);
        byte[] burst = Enumerable.Range(0, 20)
            .SelectMany(i => PacketCodec.Encode(Packet.Request("Ping", new { }, "burst-" + i))).ToArray();
        await stream.WriteAsync(burst, timeout.Token);
        var ids = new HashSet<string>();
        while (ids.Count < 20)
        {
            var packet = (await PacketCodec.ReadAsync(stream, timeout.Token))!;
            if (packet.Kind == "response") { Check.Ok(packet); ids.Add(packet.RequestId!); }
        }
        Check.That(ids.Count == 20, "Burst lost messages");

        await using var healthy = await TestPeer.ConnectAsync(port);
        using (var bad = new TcpClient())
        {
            await bad.ConnectAsync("127.0.0.1", port);
            await PacketCodec.ReadAsync(bad.GetStream(), timeout.Token);
            await bad.GetStream().WriteAsync(new byte[] { 0, 0, 0, 1, (byte)'{' }, timeout.Token);
            Check.That(await PacketCodec.ReadAsync(bad.GetStream(), timeout.Token) is null, "Malformed frame stayed connected");
        }
        using (var slow = new TcpClient())
        {
            await slow.ConnectAsync("127.0.0.1", port);
            await PacketCodec.ReadAsync(slow.GetStream(), timeout.Token);
            await slow.GetStream().WriteAsync(new byte[] { 0 }, timeout.Token);
            Check.That(await PacketCodec.ReadAsync(slow.GetStream(), timeout.Token) is null, "Partial header did not time out");
        }
        using (var invalid = new TcpClient())
        {
            await invalid.ConnectAsync("127.0.0.1", port);
            await PacketCodec.ReadAsync(invalid.GetStream(), timeout.Token);
            await PacketCodec.WriteAsync(invalid.GetStream(), new Packet { V = 2, Type = "Ping", RequestId = "invalid" }, timeout.Token);
            Check.That((await PacketCodec.ReadAsync(invalid.GetStream(), timeout.Token))?.Type == "ProtocolError", "Missing protocol rejection");
        }
        Check.Ok(await healthy.SendAsync("Ping", new { }));
    }

    private sealed class FragmentedStream(byte[] data) : MemoryStream(data)
    {
        public override ValueTask<int> ReadAsync(Memory<byte> buffer, CancellationToken cancellationToken = default) =>
            base.ReadAsync(buffer[..Math.Min(buffer.Length, 1)], cancellationToken);
    }
}
