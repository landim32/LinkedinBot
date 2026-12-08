using LinkedinBot.DTO.Models;

namespace LinkedinBot.Domain.Saas.Services;

/// <summary>
/// Allowed status changes of a job:
/// <c>Found → Analyzed → Incompatible | AutoApply | ManualPending → Applied | Failed</c>.
/// Any non-final status can go to Failed; AutoApply can fall back to ManualPending (form the bot cannot fill).
/// </summary>
public static class JobStatusFlow
{
    private static readonly Dictionary<JobStatus, JobStatus[]> Allowed = new()
    {
        [JobStatus.Found] = [JobStatus.Analyzed, JobStatus.Failed],
        [JobStatus.Analyzed] = [JobStatus.Incompatible, JobStatus.AutoApply, JobStatus.ManualPending, JobStatus.Failed],
        [JobStatus.AutoApply] = [JobStatus.Applied, JobStatus.ManualPending, JobStatus.Failed],
        [JobStatus.ManualPending] = [JobStatus.Applied, JobStatus.Failed],
        [JobStatus.Incompatible] = [],
        [JobStatus.Applied] = [],
        [JobStatus.Failed] = []
    };

    public static bool CanTransition(JobStatus from, JobStatus to) => Allowed[from].Contains(to);

    /// <summary>No further change (the bot does not touch the job again).</summary>
    public static bool IsFinal(JobStatus status) => Allowed[status].Length == 0;

    /// <summary>The cloud bot still has work to do on it (ManualPending waits for the user).</summary>
    public static bool NeedsBot(JobStatus status) => status is JobStatus.Found or JobStatus.Analyzed or JobStatus.AutoApply;
}
