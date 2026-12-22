using System.Text.Json.Nodes;
using System.Text.Json.Serialization;
using ReVerse.Capture.Capturing;
using ReVerse.Capture.Logging;
using ReVerse.Capture.Signaling;

namespace ReVerse.Capture.Serialization;

[JsonSourceGenerationOptions(PropertyNamingPolicy = JsonKnownNamingPolicy.CamelCase)]
[JsonSerializable(typeof(BodyCapture))]
[JsonSerializable(typeof(PeerPrimaryAudit))]
[JsonSerializable(typeof(SignalingPayloadAudit))]
[JsonSerializable(typeof(UdpPayload))]
[JsonSerializable(typeof(IReadOnlyList<ulong>))]
[JsonSerializable(typeof(IReadOnlyList<WireAckRange>))]
[JsonSerializable(typeof(IReadOnlyList<WireSetting>))]
internal sealed partial class LogJsonContext : JsonSerializerContext;

internal static class LogJson
{
    internal static JsonNode? ToJson(this BodyCapture body) => JsonValue.Create(body, LogJsonContext.Default.BodyCapture);

    internal static JsonNode? ToJson(this PeerPrimaryAudit primary) => JsonValue.Create(primary, LogJsonContext.Default.PeerPrimaryAudit);

    internal static JsonNode? ToJson(this SignalingPayloadAudit payload) => JsonValue.Create(payload, LogJsonContext.Default.SignalingPayloadAudit);

    internal static JsonNode? ToJson(this UdpPayload payload) => JsonValue.Create(payload, LogJsonContext.Default.UdpPayload);

    internal static JsonNode? ToJson(this IReadOnlyList<ulong> values) => JsonValue.Create(values, LogJsonContext.Default.IReadOnlyListUInt64);

    internal static JsonNode? ToJson(this IReadOnlyList<WireAckRange> ranges) => JsonValue.Create(ranges, LogJsonContext.Default.IReadOnlyListWireAckRange);

    internal static JsonNode? ToJson(this IReadOnlyList<WireSetting> entries) => JsonValue.Create(entries, LogJsonContext.Default.IReadOnlyListWireSetting);
}
