using System.Buffers.Binary;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace Shared.Protocol;

public static class PacketCodec
{
    public const int MaxBodyBytes = 16 * 1024;
    public static JsonSerializerOptions Json { get; } = new(JsonSerializerDefaults.Web)
    {
        MaxDepth = 16,
        DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull
    };

    public static byte[] Encode(Packet packet)
    {
        byte[] body = JsonSerializer.SerializeToUtf8Bytes(packet, Json);
        if (body.Length is < 1 or > MaxBodyBytes)
            throw new InvalidDataException("Thông điệp vượt giới hạn 16 KiB.");
        var frame = new byte[4 + body.Length];
        BinaryPrimitives.WriteUInt32BigEndian(frame, (uint)body.Length);
        body.CopyTo(frame, 4);
        return frame;
    }

    public static async ValueTask<Packet?> ReadAsync(Stream stream, CancellationToken ct,
        TimeSpan? frameTimeout = null)
    {
        var header = new byte[4];
        // EOF before a frame is a normal disconnect. EOF inside one is a truncated frame.
        if (await stream.ReadAsync(header.AsMemory(0, 1), ct).ConfigureAwait(false) == 0)
            return null;
        using var deadline = CancellationTokenSource.CreateLinkedTokenSource(ct);
        deadline.CancelAfter(frameTimeout ?? TimeSpan.FromSeconds(10));
        await stream.ReadExactlyAsync(header.AsMemory(1), deadline.Token).ConfigureAwait(false);
        uint length = BinaryPrimitives.ReadUInt32BigEndian(header);
        if (length is 0 or > MaxBodyBytes)
            throw new InvalidDataException("Độ dài thông điệp không hợp lệ.");
        var body = new byte[(int)length];
        await stream.ReadExactlyAsync(body, deadline.Token).ConfigureAwait(false);
        return JsonSerializer.Deserialize<Packet>(body, Json)
            ?? throw new JsonException("Thông điệp rỗng.");
    }

    public static ValueTask WriteAsync(Stream stream, Packet packet, CancellationToken ct) =>
        stream.WriteAsync(Encode(packet), ct);
}
