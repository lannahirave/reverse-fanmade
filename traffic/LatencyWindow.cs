using System.Diagnostics;
using System.Text.Json.Serialization;

namespace ReVerse.Traffic;

public sealed record LatencySummary(
    [property: JsonPropertyName("count")] long Count,
    [property: JsonPropertyName("averageMs")] double AverageMs,
    [property: JsonPropertyName("p50Ms")] double P50Ms,
    [property: JsonPropertyName("p95Ms")] double P95Ms,
    [property: JsonPropertyName("p99Ms")] double P99Ms,
    [property: JsonPropertyName("maxMs")] double MaxMs);

public sealed class LatencyWindow(int capacity = 4096)
{
    private readonly object gate = new();
    private readonly List<double> samples = [];
    private long count;
    private double total;
    private double maximum;

    public static double ElapsedMs(long started) => Round(Stopwatch.GetElapsedTime(started).TotalMilliseconds);

    public static double ElapsedMs(long started, long ended) => Round(Stopwatch.GetElapsedTime(started, ended).TotalMilliseconds);

    public void AddSince(long started) => Add(Stopwatch.GetElapsedTime(started).TotalMilliseconds);

    public void Add(double milliseconds)
    {
        lock (gate)
        {
            count++;
            total += milliseconds;
            maximum = Math.Max(maximum, milliseconds);
            if (samples.Count < capacity) samples.Add(milliseconds);
            else if (Random.Shared.NextInt64(count) is var slot && slot < capacity) samples[(int)slot] = milliseconds;
        }
    }

    public LatencySummary? Take()
    {
        double[] sorted;
        long taken;
        double sum, max;
        lock (gate)
        {
            if (count == 0) return null;
            sorted = [.. samples];
            (taken, sum, max) = (count, total, maximum);
            samples.Clear();
            (count, total, maximum) = (0, 0, 0);
        }
        Array.Sort(sorted);
        double Percentile(double rank) => Round(sorted[Math.Clamp((int)Math.Ceiling(rank * sorted.Length) - 1, 0, sorted.Length - 1)]);
        return new(taken, Round(sum / taken), Percentile(.5), Percentile(.95), Percentile(.99), Round(max));
    }

    private static double Round(double value) => Math.Round(value, 3);
}
