using System.Text.Json.Nodes;
using ReVerse.Traffic;

namespace ReVerse.Capture.Capturing;

public sealed class RequestLog(string directoryPath) : IDisposable
{
    private readonly JsonFileLog log = new(directoryPath, "requests");
    public string DirectoryPath => log.DirectoryPath;
    public Exception? LastError => log.LastError;
    public event Action<Exception>? Failed { add => log.Failed += value; remove => log.Failed -= value; }

    public Task WriteAsync(JsonObject value)
    {
        log.Write(value.ToJsonString());
        return Task.CompletedTask;
    }

    public void Dispose() => log.Dispose();
}
