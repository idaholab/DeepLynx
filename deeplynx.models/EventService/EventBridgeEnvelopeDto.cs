using System.Text.Json;
using System.Text.Json.Serialization;

namespace deeplynx.models;

/// <summary>
/// EventBridge event envelope structure.
/// See: https://docs.aws.amazon.com/eventbridge/latest/userguide/eb-events.html
/// </summary>
public class EventBridgeEnvelope
{
    [JsonPropertyName("version")]
    public string Version { get; set; } = "";

    [JsonPropertyName("id")]
    public string Id { get; set; } = "";

    [JsonPropertyName("detail-type")]
    public string DetailType { get; set; } = "";

    [JsonPropertyName("source")]
    public string Source { get; set; } = "";

    [JsonPropertyName("time")]
    public string Time { get; set; } = "";

    [JsonPropertyName("region")]
    public string Region { get; set; } = "";

    [JsonPropertyName("resources")]
    public List<string> Resources { get; set; } = [];

    [JsonPropertyName("detail")]
    public JsonElement Detail { get; set; }
}
