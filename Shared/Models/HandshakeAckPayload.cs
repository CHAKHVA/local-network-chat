using System.Text.Json.Serialization;

namespace Shared.Models;

public sealed class HandshakeAckPayload
{
    [JsonPropertyName("message")]
    public string Message { get; init; } = "Welcome";
}
