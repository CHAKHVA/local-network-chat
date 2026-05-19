using System.Text.Json.Serialization;

namespace Shared.Models;

public sealed class TextAckPayload
{
    [JsonPropertyName("received")]
    public bool Received { get; init; } = true;
}
