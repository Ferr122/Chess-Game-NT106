using System.Text.Json;

namespace Shared.Protocol;

public sealed record Packet
{
    public int V { get; init; } = 1;
    public string Kind { get; init; } = "request";
    public string Type { get; init; } = "";
    public string? RequestId { get; init; }
    public bool? Ok { get; init; }
    public string? Code { get; init; }
    public string? Message { get; init; }
    public JsonElement Data { get; init; } = JsonSerializer.SerializeToElement(new { });

    public static Packet Request<T>(string type, T data, string? id = null) => new()
    {
        Type = type, RequestId = id ?? Guid.NewGuid().ToString("N"),
        Data = JsonSerializer.SerializeToElement(data, PacketCodec.Json)
    };

    public static Packet Reply(Packet request, object? data = null, string code = "OK",
        string message = "Thành công.", bool ok = true) => new()
    {
        Kind = "response", Type = request.Type, RequestId = request.RequestId,
        Ok = ok, Code = code, Message = message,
        Data = JsonSerializer.SerializeToElement(data ?? new { }, PacketCodec.Json)
    };

    public static Packet Event(string type, object data) => new()
    {
        Kind = "event", Type = type,
        Data = JsonSerializer.SerializeToElement(data, PacketCodec.Json)
    };

    public T Read<T>() => Data.Deserialize<T>(PacketCodec.Json)
        ?? throw new JsonException("Thiếu dữ liệu yêu cầu.");
}
