using System.Text.Encodings.Web;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.Json.Serialization;
using ReVerse.Capture.Persistence;
using ReVerse.Capture.Protocol;

namespace ReVerse.Capture.Serialization;

[JsonSourceGenerationOptions(JsonSerializerDefaults.Web)]
[JsonSerializable(typeof(JsonObject))]
[JsonSerializable(typeof(RelayLoginRequest))]
[JsonSerializable(typeof(RelayAccounts.LoginResult))]
[JsonSerializable(typeof(SaveWrite))]
[JsonSerializable(typeof(SaveSnapshot))]
[JsonSerializable(typeof(BattlePassState))]
internal sealed partial class WebJsonContext : JsonSerializerContext
{
    internal static WebJsonContext Http { get; } = new(new JsonSerializerOptions(JsonSerializerDefaults.Web)
    {
        Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping
    });
}
