namespace LinkedinBot.Domain.Saas.Models;

/// <summary>
/// SaaS: one status change of a <see cref="UserJob"/> (table saas.job_status_transitions): from, to, reason, the AI
/// score at that moment and when. Written in the same transaction as the job.
/// </summary>
public class JobStatusTransition
{
    public long JobStatusTransitionId { get; set; }
    public long UserId { get; set; }
    public long UserJobId { get; set; }

    /// <summary>Null for the first status of the job.</summary>
    public JobStatus? FromStatus { get; set; }

    public JobStatus ToStatus { get; set; }

    /// <summary>A REASON_* message of <see cref="UserJob"/> or the AI's reasoning, never an exception message.</summary>
    public string? Reason { get; set; }

    public double? Score { get; set; }
    public DateTime CreatedAt { get; set; }
}
