namespace LinkedinBot.Domain.Saas.Models;

/// <summary>
/// A status change <see cref="JobStatusFlow"/> does not allow. It is a bug in the code, not an error of the job: the
/// cloud cycle logs it and leaves the job as it is. Never an API response. The message holds no job or user data.
/// </summary>
public sealed class InvalidJobTransitionException : InvalidOperationException
{
    public InvalidJobTransitionException(long userJobId, JobStatus from, JobStatus to)
        : base($"Job {userJobId}: invalid status change {from} → {to}.")
    {
        UserJobId = userJobId;
        From = from;
        To = to;
    }

    public long UserJobId { get; }
    public JobStatus From { get; }
    public JobStatus To { get; }
}
