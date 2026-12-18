namespace LinkedinBot.DTO.Models;

/// <summary>SaaS cloud bot queue (LinkedinBot.CloudWorker, Hangfire). Section "BotQueue".</summary>
public class BotQueueSettings
{
    public const string SectionName = "BotQueue";

    /// <summary>Hangfire queue of the bot runs (one per user's search).</summary>
    public const string BOT_RUN_QUEUE = "bot";

    /// <summary>Hangfire queue of everything else (the recurring dispatcher).</summary>
    public const string DEFAULT_QUEUE = "default";

    /// <summary>Extra time, past the longest possible run (every attempt + delays), before a run counts as abandoned.</summary>
    public const int STALE_RUN_MARGIN_MINUTES = 60;

    /// <summary>
    /// Extra time a job stays hidden from other workers past <see cref="UserLockTimeout"/>, so the job of a crashed
    /// worker only comes back after the user lock that worker left behind has expired.
    /// </summary>
    public const int JOB_INVISIBILITY_MARGIN_MINUTES = 1;

    /// <summary>
    /// Extra time the per-user lock lives past <see cref="RunTimeoutMinutes"/>, so a run that ends by timeout can still
    /// close the browser and save its result while it holds the lock.
    /// </summary>
    public const int USER_LOCK_MARGIN_MINUTES = 5;

    public static readonly int[] DefaultRetryDelaysSeconds = [60, 300];

    /// <summary>Postgres schema of the Hangfire tables (same database as the SaaS, apart from the "saas" schema).</summary>
    public string HangfireSchema { get; set; } = "hangfire";

    /// <summary>Parallel bot runs per CloudWorker instance (each one holds a browser: memory bound).</summary>
    public int WorkerCount { get; set; } = 2;

    /// <summary>Executions of a failing run before it goes to the dead-letter (first try included).</summary>
    public int MaxAttempts { get; set; } = 3;

    /// <summary>
    /// Delay before each retry, in seconds (the last value repeats). Empty = <see cref="DefaultRetryDelaysSeconds"/>.
    /// No initializer on purpose: the configuration binder appends to an existing array instead of replacing it.
    /// </summary>
    public int[] RetryDelaysSeconds { get; set; } = [];

    /// <summary>A run that does not finish in this time is cancelled (counts as a failed attempt).</summary>
    public int RunTimeoutMinutes { get; set; } = 30;

    /// <summary>
    /// How long the per-user lock (<c>DistributedLockTimeout</c>) is valid: the longest a run can take plus
    /// <see cref="USER_LOCK_MARGIN_MINUTES"/>. The lock is not renewed, so it has to cover the whole run, or another
    /// worker could take the user's lock while the run is still going.
    /// </summary>
    public TimeSpan UserLockTimeout() => TimeSpan.FromMinutes((double)RunTimeoutMinutes + USER_LOCK_MARGIN_MINUTES);

    /// <summary>
    /// How long a job stays hidden from other workers after its last renewal (<c>InvisibilityTimeout</c>). The running
    /// worker keeps renewing it. After a crash the job must not come back before the user lock expires: its retries
    /// would all fail on the lock and the run would go to the dead-letter.
    /// </summary>
    public TimeSpan JobInvisibilityTimeout() => UserLockTimeout() + TimeSpan.FromMinutes(JOB_INVISIBILITY_MARGIN_MINUTES);

    /// <summary>Most runs enqueued per dispatch (once a minute), to spread the load.</summary>
    public int MaxDispatchPerMinute { get; set; } = 100;

    /// <summary>Delay before retry number <paramref name="retry"/> (0-based).</summary>
    public int RetryDelaySeconds(int retry)
    {
        var delays = RetryDelaysSeconds.Length > 0 ? RetryDelaysSeconds : DefaultRetryDelaysSeconds;
        return delays[Math.Clamp(retry, 0, delays.Length - 1)];
    }

    /// <summary>Delays of every retry (MaxAttempts - 1 values, at least one).</summary>
    public int[] RetryDelays() =>
        Enumerable.Range(0, Math.Max(MaxAttempts - 1, 1)).Select(RetryDelaySeconds).ToArray();

    /// <summary>
    /// How long a run can stay active (queued, running or waiting for a retry) before the dispatcher treats it as
    /// abandoned (e.g. the worker died, or the job failed before the run started): every attempt timing out, every
    /// retry delay and <see cref="STALE_RUN_MARGIN_MINUTES"/>.
    /// </summary>
    public TimeSpan MaxRunLifetime() =>
        TimeSpan.FromMinutes((double)MaxAttempts * RunTimeoutMinutes + STALE_RUN_MARGIN_MINUTES)
        + TimeSpan.FromSeconds(RetryDelays().Take(Math.Max(MaxAttempts - 1, 0)).Sum(d => (long)d));
}
