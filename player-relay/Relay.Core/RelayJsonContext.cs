using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.Json.Serialization;

namespace ReVerse.Relay;

[JsonSourceGenerationOptions(WriteIndented = true)]
[JsonSerializable(typeof(RelaySettings))]
public sealed partial class RelaySettingsJsonContext : JsonSerializerContext;

[JsonSourceGenerationOptions(JsonSerializerDefaults.Web)]
[JsonSerializable(typeof(JsonObject))]
[JsonSerializable(typeof(RelayAccount))]
internal sealed partial class RelayJsonContext : JsonSerializerContext;

internal sealed record RelayAccount(string AccountId, string Username, string SessionToken);
