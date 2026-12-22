using System.Diagnostics;
using System.Text.Json.Nodes;
using Microsoft.AspNetCore.Http.Features;
using ReVerse.Traffic;

namespace ReVerse.Capture.Middleware;

public sealed class DetailedTrafficMiddleware(RequestDelegate next, DetailedTrafficLog log)
{
    public const string ContextKey = "detailedTrafficId";
    public const string RelayTraceHeader = "X-Relay-Trace-Id";

    public async Task Invoke(HttpContext context)
    {
        if (!log.IsEnabled)
        {
            await next(context);
            return;
        }

        var id = Guid.NewGuid().ToString("N");
        var started = Stopwatch.GetTimestamp();
        var timing = new RequestTiming(started);
        context.Items[ContextKey] = id;
        context.Items[typeof(RequestTiming)] = timing;
        var relayTraceId = context.Request.Headers[RelayTraceHeader].ToString() is { Length: > 0 and <= 64 } trace ? trace : null;
        var rawTarget = context.Features.Get<IHttpRequestFeature>()?.RawTarget ?? context.Request.Path + context.Request.QueryString;
        var remoteAddress = context.Connection.RemoteIpAddress?.ToString();
        var remotePort = context.Connection.RemotePort;
        var isWebSocket = context.WebSockets.IsWebSocketRequest;
        double? responseStartedMs = null;
        context.Response.OnStarting(() =>
        {
            responseStartedMs = LatencyWindow.ElapsedMs(started);
            return Task.CompletedTask;
        });
        var requestHeaders = context.Request.Headers.ToDictionary(p => p.Key, p =>
            p.Key.Equals(Configuration.AccessOptions.HeaderName, StringComparison.OrdinalIgnoreCase) ? ["[REDACTED]"] : p.Value.ToArray());
        log.Write("httpRequestStart", new JsonObject
        {
            ["id"] = id,
            ["method"] = context.Request.Method,
            ["url"] = $"{context.Request.Scheme}://{context.Request.Host}{rawTarget}",
            ["rawTarget"] = rawTarget,
            ["protocol"] = context.Request.Protocol,
            ["remoteAddress"] = remoteAddress,
            ["remotePort"] = remotePort,
            ["localAddress"] = context.Connection.LocalIpAddress?.ToString(),
            ["localPort"] = context.Connection.LocalPort,
            ["headers"] = requestHeaders.ToJson()
        }, DetailedTrafficLog.SizeOf(requestHeaders) + 2 * DetailedTrafficLog.SizeOf(rawTarget));

        var requestBody = context.Request.Body;
        var responseBody = context.Response.Body;
        if (!isWebSocket)
        {
            context.Request.Body = new TrafficTapStream(requestBody, onRead: bytes =>
            {
                if (log.IsActive) log.Write("httpRequestBody", new JsonObject { ["id"] = id, ["payload"] = DetailedTrafficLog.Payload(bytes) }, bytes.Length);
            });
            context.Response.Body = new TrafficTapStream(responseBody, onWrite: bytes =>
            {
                if (log.IsActive) log.Write("httpResponseBody", new JsonObject { ["id"] = id, ["payload"] = DetailedTrafficLog.Payload(bytes) }, bytes.Length);
            });
        }

        try
        {
            await next(context);
        }
        catch (Exception exception)
        {
            var error = exception.ToString();
            log.Write("httpError", new JsonObject { ["id"] = id, ["error"] = error }, DetailedTrafficLog.SizeOf(error));
            throw;
        }
        finally
        {
            if (!isWebSocket)
            {
                context.Request.Body = requestBody;
                context.Response.Body = responseBody;
            }
            var responseHeaders = context.Response.Headers.ToDictionary(p => p.Key, p => p.Value.ToArray());
            log.Write("httpResponseEnd", new JsonObject
            {
                ["id"] = id,
                ["relayTraceId"] = relayTraceId,
                ["method"] = context.Request.Method,
                ["path"] = context.Request.Path.Value,
                ["isWebSocket"] = isWebSocket,
                ["responseStartedMs"] = responseStartedMs,
                ["durationMs"] = LatencyWindow.ElapsedMs(started),
                ["phasesMs"] = timing.Snapshot().ToJson(),
                ["statusCode"] = context.Response.StatusCode,
                ["headers"] = responseHeaders.ToJson(),
                ["remoteAddress"] = remoteAddress,
                ["remotePort"] = remotePort
            }, DetailedTrafficLog.SizeOf(responseHeaders) + DetailedTrafficLog.SizeOf(context.Request.Path.Value));
        }
    }
}
