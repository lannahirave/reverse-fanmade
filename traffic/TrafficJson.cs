using System.Text.Json.Nodes;
using System.Text.Json.Serialization;

namespace ReVerse.Traffic;

[JsonSerializable(typeof(TrafficPayload))]
[JsonSerializable(typeof(LatencySummary))]
[JsonSerializable(typeof(string[]))]
[JsonSerializable(typeof(Dictionary<string, string?[]>))]
[JsonSerializable(typeof(Dictionary<string, double>))]
internal sealed partial class TrafficJsonContext : JsonSerializerContext;

public static class TrafficJson
{
    public static JsonNode? ToJson(this TrafficPayload payload) => JsonValue.Create(payload, TrafficJsonContext.Default.TrafficPayload);

    public static JsonNode? ToJson(this LatencySummary? summary) => JsonValue.Create(summary, TrafficJsonContext.Default.LatencySummary!);

    public static JsonNode? ToJson(this string[] values) => JsonValue.Create(values, TrafficJsonContext.Default.StringArray);

    public static JsonNode? ToJson(this Dictionary<string, string?[]> headers) =>
        JsonValue.Create(headers, TrafficJsonContext.Default.DictionaryStringStringArray);

    public static JsonNode? ToJson(this Dictionary<string, double> values) => JsonValue.Create(values, TrafficJsonContext.Default.DictionaryStringDouble);

    public static JsonArray ToJsonArray(this IEnumerable<JsonNode?> items) => new([.. items]);
}
