using System.Text.Json.Serialization;

namespace Shared.Models;

public sealed class HandshakeRejectPayload
{
    [JsonPropertyName("reason")]
    public string Reason { get; init; } = string.Empty;
}
