namespace LinkedinBot.Domain.Saas.Models;

/// <summary>What the cloud bot does with an analyzed job (decided by <c>CloudJobRoutingService</c>).</summary>
public enum CloudJobAction
{
    /// <summary>Compatible Easy Apply job: <see cref="JobStatus.AutoApply"/>, the bot applies.</summary>
    Apply = 1,

    /// <summary>Not compatible or below the search's threshold: <see cref="JobStatus.Incompatible"/>, dismissed from the feed.</summary>
    Dismiss = 2,

    /// <summary>Compatible but external: <see cref="JobStatus.ManualPending"/> (the cloud never applies outside LinkedIn).</summary>
    Skip = 3,

    /// <summary>Compatible but how to apply is unknown: counts an attempt and is read again by a later run.</summary>
    Retry = 4
}

/// <summary>Decision for one analyzed job: the action, the status it moves to and the reason to record.</summary>
public record CloudJobDecision(
    CloudJobAction Action, JobStatus Status, string? Reason, PendingReasonCode? PendingReasonCode = null)
{
    /// <summary>Address read for an external job, before it is validated and stored.</summary>
    public string? ExternalApplyUrl { get; init; }
}
