using ReVerse.Capture.Configuration;

namespace ReVerse.Capture.Logging;

public sealed class LogCleanup(CaptureOptions capture, IHostEnvironment environment, ILogger<LogCleanup> logger) : BackgroundService
{
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        if (capture.LogRetentionDays <= 0)
            return;
        using var timer = new PeriodicTimer(TimeSpan.FromHours(6));
        do
        {
            Clean(Path.GetFullPath(capture.LogDirectory, environment.ContentRootPath), DateTime.UtcNow.AddDays(-capture.LogRetentionDays));
        }
        while (await timer.WaitForNextTickAsync(stoppingToken));
    }

    public void Clean(string directory, DateTime olderThan)
    {
        if (!Directory.Exists(directory))
            return;
        foreach (var file in Directory.EnumerateFiles(directory).Where(file => Path.GetExtension(file) is ".jsonl" or ".log" or ".txt"))
        {
            try
            {
                if (File.GetLastWriteTimeUtc(file) < olderThan)
                    File.Delete(file);
            }
            catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
            {
                logger.LogWarning(exception, "Old log file could not be deleted: {File}", Path.GetFileName(file));
            }
        }
    }
}
