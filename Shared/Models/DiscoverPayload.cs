using System.Text.Json.Serialization;

namespace Shared.Models;

public sealed class DiscoverPayload
{
    [JsonPropertyName("nickname")]
    public string Nickname { get; init; } = string.Empty;

    [JsonPropertyName("deadline")]
    public DateTime Deadline { get; init; }

    [JsonPropertyName("tcpPort")]
    public int TcpPort { get; init; }

    [JsonPropertyName("requestId")]
    public string RequestId { get; init; } = string.Empty;
}
