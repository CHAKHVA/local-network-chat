using System.Text.Json.Serialization;

namespace Shared.Models;

public sealed class TextPayload
{
    [JsonPropertyName("content")]
    public string Content { get; init; } = string.Empty;
}
