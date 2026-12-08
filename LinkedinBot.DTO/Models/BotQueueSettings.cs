namespace LinkedinBot.DTO.Models;

/// <summary>SaaS cloud bot queue (LinkedinBot.CloudWorker, Hangfire).</summary>
public class BotQueueSettings
{
    public const string SectionName = "BotQueue";

    /// <summary>Postgres schema of the Hangfire tables (same database as the SaaS, apart from the "saas" schema).</summary>
    public string HangfireSchema { get; set; } = "hangfire";

    /// <summary>Parallel bot runs per CloudWorker instance (each one will hold a browser: memory bound).</summary>
    public int WorkerCount { get; set; } = 2;

    /// <summary>Executions of a failing run before it goes to the dead-letter (first try included).</summary>
    public int MaxAttempts { get; set; } = 3;

    public static readonly int[] DefaultRetryDelaysSeconds = [60, 300];

    /// <summary>
    /// Delay before each retry, in seconds (the last value repeats). Empty = <see cref="DefaultRetryDelaysSeconds"/>.
    /// No initializer on purpose: the configuration binder appends to an existing array instead of replacing it.
    /// </summary>
    public int[] RetryDelaysSeconds { get; set; } = [];

    /// <summary>Delay before retry number <paramref name="retry"/> (0-based).</summary>
    public int RetryDelaySeconds(int retry)
    {
        var delays = RetryDelaysSeconds.Length > 0 ? RetryDelaysSeconds : DefaultRetryDelaysSeconds;
        return delays[Math.Min(retry, delays.Length - 1)];
    }

    /// <summary>A run that does not finish in this time is cancelled (counts as a failed attempt).</summary>
    public int RunTimeoutMinutes { get; set; } = 30;

    /// <summary>Most runs enqueued per dispatch (once a minute), to spread the load.</summary>
    public int MaxDispatchPerMinute { get; set; } = 100;
}
