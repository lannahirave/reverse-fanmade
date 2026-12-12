using System.Diagnostics;
using ReVerse.Traffic;

namespace ReVerse.Capture.Middleware;

public sealed class RequestTiming(long started)
{
    private readonly Dictionary<string, double> phases = new(StringComparer.Ordinal);
    private long previous = started;

    public static void Mark(HttpContext context, string phase)
    {
        if (context.Items.TryGetValue(typeof(RequestTiming), out var value) && value is RequestTiming timing) timing.Mark(phase);
    }

    private void Mark(string phase)
    {
        var now = Stopwatch.GetTimestamp();
        phases[phase] = phases.GetValueOrDefault(phase) + LatencyWindow.ElapsedMs(previous, now);
        previous = now;
    }

    public Dictionary<string, double> Snapshot() => new(phases, StringComparer.Ordinal);
}
