using System.Text;
using System.Text.Json;

namespace Shared.Protocol;

public static class FrameSerializer
{
    private static readonly JsonSerializerOptions JsonOpts = new() { WriteIndented = false };

    public static byte[] Encode<T>(string messageType, T payload)
    {
        string json = JsonSerializer.Serialize(payload, JsonOpts);
        string frame = $"{messageType} {json}\n";
        return Encoding.UTF8.GetBytes(frame);
    }

    public static bool TryDecode(string line, out string messageType, out string rawJson)
    {
        messageType = string.Empty;
        rawJson = string.Empty;

        int spaceIndex = line.IndexOf(' ');
        if (spaceIndex < 1) return false;

        messageType = line[..spaceIndex];
        rawJson = line[(spaceIndex + 1)..];
        return true;
    }

    public static T? DeserializePayload<T>(string rawJson)
        => JsonSerializer.Deserialize<T>(rawJson, JsonOpts);
}
