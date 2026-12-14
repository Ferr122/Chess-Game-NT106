using System.Text.Json;
using System.Text.Json.Serialization;

namespace ChessClient;

// Distributed alongside the player executable. Hosted connections always use TLS.
[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
internal sealed record ServerAddress(string Host, int Port = 9000, string? CertificateSha256 = null)
{
    public static ServerAddress? Load()
    {
        string path = Path.Combine(AppContext.BaseDirectory, "server.json");
        string json;
        try { json = File.ReadAllText(path); }
        catch (FileNotFoundException) { return null; }

        ServerAddress address;
        try { address = JsonSerializer.Deserialize<ServerAddress>(json, JsonSerializerOptions.Web)
            ?? throw new InvalidDataException("Thiếu cấu hình máy chủ."); }
        catch (JsonException error) { throw new InvalidDataException("Cấu hình máy chủ sai định dạng.", error); }
        if (string.IsNullOrWhiteSpace(address.Host) || address.Host != address.Host.Trim() ||
            Uri.CheckHostName(address.Host) == UriHostNameType.Unknown || address.Port is < 1 or > 65535)
            throw new InvalidDataException("Địa chỉ hoặc cổng máy chủ không hợp lệ.");
        if (address.CertificateSha256 is { } pin && (pin.Length != 64 || !pin.All(char.IsAsciiHexDigit)))
            throw new InvalidDataException("Mã SHA-256 phải có 64 ký tự hex.");
        return address;
    }
}
