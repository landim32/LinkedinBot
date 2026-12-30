namespace LinkedinBot.Domain.Saas.Models;

/// <summary>
/// SaaS: one execution of the cloud bot for one of the user's searches (table saas.bot_runs, a Hangfire job in
/// LinkedinBot.CloudWorker). Kept after it ends, so the panel can show the history and the dead-letter. At most one
/// active run (<see cref="ActiveStatuses"/>) per user, enforced by a partial unique index.
/// </summary>
public class BotRun
{
    public const int JOB_ID_MAX_LENGTH = 100;
    public const int REASON_MAX_LENGTH = 200;

    // Reasons shown to the user (constitution: never an exception message in a persisted and exposed field).
    public const string REASON_SEARCH_UNAVAILABLE = "The search was disabled or deleted.";
    public const string REASON_PAUSED = "The bot is paused.";
    public const string REASON_FAILED_WILL_RETRY = "The run failed. It will be retried.";
    public const string REASON_FAILED = "The run failed on every attempt.";
    public const string REASON_TIMED_OUT_WILL_RETRY = "The run took too long. It will be retried.";
    public const string REASON_TIMED_OUT = "The run took too long on every attempt.";
    public const string REASON_ABANDONED = "The run did not finish in time and was abandoned.";
    public const string REASON_NO_RESUME = "No resume: upload one in the panel.";
    public const string REASON_NO_LINKEDIN_SESSION = "No LinkedIn session: connect LinkedIn in the panel.";

    public const string REASON_SESSION_EXPIRED = "The LinkedIn session expired: reconnect LinkedIn.";
    public const string REASON_VERIFICATION_REQUIRED =
        "LinkedIn asked for a security verification: complete it in your browser and reconnect.";
    public const string REASON_LOGIN_REFUSED = "LinkedIn refused the stored credentials: reconnect LinkedIn.";
    public const string REASON_ACCESS_UNCONFIRMED = "LinkedIn access could not be confirmed. It is checked again on the next run.";
    public const string REASON_ACCESS_UNCONFIRMED_PAUSED =
        "LinkedIn access could not be confirmed in 3 runs in a row: resume the bot or reconnect LinkedIn.";

    public static readonly BotRunStatus[] ActiveStatuses = [BotRunStatus.Queued, BotRunStatus.Running, BotRunStatus.Retrying];

    public long BotRunId { get; set; }
    public long UserId { get; set; }

    /// <summary>Null when the search was deleted after the run.</summary>
    public long? SearchPreferenceId { get; set; }

    public BotRunStatus Status { get; set; } = BotRunStatus.Queued;

    /// <summary>Executions so far (1 on the first try, more after retries).</summary>
    public int Attempts { get; set; }

    /// <summary>Hangfire job id (to find the job on the Hangfire side).</summary>
    public string? JobId { get; set; }

    /// <summary>Why it was skipped or failed: one of the REASON_* messages, never an exception message.</summary>
    public string? Reason { get; set; }

    public DateTime QueuedAt { get; set; }
    public DateTime? StartedAt { get; set; }
    public DateTime? FinishedAt { get; set; }

    public bool IsActive => ActiveStatuses.Contains(Status);
}

/// <summary>Stored as integer (constitution). Starts at 1, the column default.</summary>
public enum BotRunStatus
{
    Queued = 1,
    Running = 2,

    /// <summary>Failed, a retry is scheduled.</summary>
    Retrying = 3,

    Succeeded = 4,

    /// <summary>Not executed (e.g. the user paused the bot, or the search was disabled/deleted meanwhile).</summary>
    Skipped = 5,

    /// <summary>Failed on every attempt (or abandoned): kept for inspection, not retried again.</summary>
    DeadLetter = 6
}
