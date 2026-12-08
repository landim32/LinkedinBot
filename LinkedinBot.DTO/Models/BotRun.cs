namespace LinkedinBot.DTO.Models;

/// <summary>
/// SaaS: one execution of the cloud bot for one of the user's searches (a Hangfire job in LinkedinBot.CloudWorker).
/// Kept after it ends, so the panel can show the history and the failures that went to the dead-letter.
/// </summary>
public class BotRun
{
    public Guid Id { get; set; }
    public Guid UserId { get; set; }
    public Guid SearchPreferenceId { get; set; }

    public BotRunStatus Status { get; set; } = BotRunStatus.Queued;

    /// <summary>Executions so far (1 on the first try, more after retries).</summary>
    public int Attempts { get; set; }

    /// <summary>Hangfire job id (to find the job on the Hangfire side).</summary>
    public string? JobId { get; set; }

    /// <summary>Last error (message only, never secrets) or the reason it was skipped.</summary>
    public string? Error { get; set; }

    public DateTime QueuedAt { get; set; }
    public DateTime? StartedAt { get; set; }
    public DateTime? FinishedAt { get; set; }

    public bool IsActive => Status is BotRunStatus.Queued or BotRunStatus.Running or BotRunStatus.Retrying;
}

public enum BotRunStatus
{
    Queued,
    Running,
    /// <summary>Failed, a retry is scheduled.</summary>
    Retrying,
    Succeeded,
    /// <summary>Not executed (e.g. the user paused the bot, or the search was disabled/deleted meanwhile).</summary>
    Skipped,
    /// <summary>Failed on every attempt: kept for inspection, not retried again (dead-letter).</summary>
    DeadLetter
}
