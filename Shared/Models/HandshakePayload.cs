using System.Text.Json.Serialization;

namespace Shared.Models;

public sealed class HandshakePayload
{
    [JsonPropertyName("requestId")]
    public string RequestId { get; init; } = string.Empty;
}
