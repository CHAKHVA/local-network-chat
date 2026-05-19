using System.Text.Json.Serialization;

namespace Shared.Models;

public sealed class ClosePayload
{
    [JsonPropertyName("reason")]
    public string Reason { get; init; } = string.Empty;
}

public sealed class CloseAckPayload
{
}
