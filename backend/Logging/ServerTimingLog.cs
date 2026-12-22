using System.Diagnostics;
using System.Text.Json.Nodes;
using ReVerse.Traffic;

namespace ReVerse.Capture.Logging;

public sealed class ServerTimingLog(DetailedTrafficLog detailed) : BackgroundService
{
    public static readonly TimeSpan Interval = TimeSpan.FromSeconds(5);

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        using var timer = new PeriodicTimer(Interval);
        try
        {
            var previous = Snapshot.Take();
            while (await timer.WaitForNextTickAsync(stoppingToken))
            {
                var current = Snapshot.Take();
                if (detailed.IsEnabled)
                {
                    var queued = Stopwatch.GetTimestamp();
                    var threadPoolDelayMs = await Task.Run(() => LatencyWindow.ElapsedMs(queued), stoppingToken);
                    var elapsedMs = LatencyWindow.ElapsedMs(previous.Timestamp, current.Timestamp);
                    detailed.Write("serverTiming", new JsonObject
                    {
                        ["intervalMs"] = elapsedMs,
                        ["cpuPercent"] = Math.Round((current.Cpu - previous.Cpu).TotalMilliseconds / elapsedMs / Environment.ProcessorCount * 100, 1),
                        ["gcPauseMs"] = Math.Round((current.GcPause - previous.GcPause).TotalMilliseconds, 3),
                        ["gen0Collections"] = current.Gen0 - previous.Gen0, ["gen1Collections"] = current.Gen1 - previous.Gen1,
                        ["gen2Collections"] = current.Gen2 - previous.Gen2, ["allocatedBytes"] = current.Allocated - previous.Allocated,
                        ["threadPoolDelayMs"] = threadPoolDelayMs, ["threadPoolThreads"] = ThreadPool.ThreadCount, ["threadPoolPending"] = ThreadPool.PendingWorkItemCount,
                        ["lockContentions"] = current.Contentions - previous.Contentions,
                        ["detailedLog"] = detailed.TakeStatus()
                    });
                }
                previous = current;
            }
        }
        catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested) { }
    }

    private readonly record struct Snapshot(long Timestamp, TimeSpan Cpu, TimeSpan GcPause, int Gen0, int Gen1, int Gen2, long Allocated, long Contentions)
    {
        public static Snapshot Take() => new(Stopwatch.GetTimestamp(), Environment.CpuUsage.TotalTime, GC.GetTotalPauseDuration(),
            GC.CollectionCount(0), GC.CollectionCount(1), GC.CollectionCount(2), GC.GetTotalAllocatedBytes(), Monitor.LockContentionCount);
    }
}
