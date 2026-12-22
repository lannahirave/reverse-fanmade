using System.Text;
using System.Text.Json.Nodes;

namespace ReVerse.Capture.Protocol;

public static class RebeTokenFactory
{
    public const long LifetimeSeconds = 7 * 24 * 60 * 60;


    public static string New(long issuedAtSeconds)
    {
        var payload = new JsonObject { ["iat"] = issuedAtSeconds, ["exp"] = issuedAtSeconds + LifetimeSeconds, ["linked"] = true }.ToJsonString();
        var encoded = Convert.ToBase64String(Encoding.UTF8.GetBytes(payload)).TrimEnd('=');
        return $"header.{encoded}.{Guid.NewGuid():N}";
    }
}
