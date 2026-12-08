using LinkedinBot.Infra.Interfaces.AppServices;

namespace LinkedinBot.CloudWorker.AppServices;

/// <summary>
/// Current SaaS user inside a job (one DI scope per job). Set by the job before it touches tenant data,
/// so tenant-filtered services (job history, LinkedIn session vault) see only that user's rows.
/// Unset (<see cref="Guid.Empty"/>) matches no tenant data.
/// </summary>
public class JobUserContext : ICurrentUserAccessor
{
    public Guid UserId { get; private set; }

    public void Set(Guid userId)
    {
        if (UserId != Guid.Empty && UserId != userId)
            throw new InvalidOperationException("The job user is already set to another user.");
        UserId = userId;
    }
}
