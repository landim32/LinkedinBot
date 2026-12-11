namespace LinkedinBot.Domain.Saas.Models;

/// <summary>
/// Status of a job in the SaaS (issue #11). Stored as integer (constitution), starting at 1, the column default.
/// Allowed changes are in <see cref="JobStatusFlow"/>.
/// </summary>
public enum JobStatus
{
    /// <summary>Encontrada: collected by a search, not analyzed yet.</summary>
    Found = 1,

    /// <summary>Analisada: the AI scored it.</summary>
    Analyzed = 2,

    /// <summary>Incompatível: not compatible or below the search's threshold (final).</summary>
    Incompatible = 3,

    /// <summary>AutoAplicar: compatible Easy Apply job, the bot applies.</summary>
    AutoApply = 4,

    /// <summary>ManualPendente: compatible, but the user applies (external site, or a form the bot could not fill).</summary>
    ManualPending = 5,

    /// <summary>Aplicada (final).</summary>
    Applied = 6,

    /// <summary>Falhou: failed on every attempt (final).</summary>
    Failed = 7
}

/// <summary>
/// Allowed status changes of a job:
/// <c>Found → Analyzed → Incompatible | AutoApply | ManualPending → Applied | Failed</c>.
/// Any status the bot still works on can go to Failed; AutoApply falls back to ManualPending when the bot cannot fill
/// the form; the user may mark a ManualPending job as Applied.
/// </summary>
public static class JobStatusFlow
{
    private static readonly Dictionary<JobStatus, JobStatus[]> ALLOWED = new()
    {
        [JobStatus.Found] = [JobStatus.Analyzed, JobStatus.Failed],
        [JobStatus.Analyzed] = [JobStatus.Incompatible, JobStatus.AutoApply, JobStatus.ManualPending, JobStatus.Failed],
        [JobStatus.AutoApply] = [JobStatus.Applied, JobStatus.ManualPending, JobStatus.Failed],
        [JobStatus.ManualPending] = [JobStatus.Applied],
        [JobStatus.Incompatible] = [],
        [JobStatus.Applied] = [],
        [JobStatus.Failed] = []
    };

    public static bool CanTransition(JobStatus from, JobStatus to) =>
        ALLOWED.TryGetValue(from, out var allowed) && allowed.Contains(to);

    /// <summary>No further change.</summary>
    public static bool IsFinal(JobStatus status) => ALLOWED.TryGetValue(status, out var allowed) && allowed.Length == 0;

    /// <summary>The cloud bot still has work to do on it (ManualPending waits for the user).</summary>
    public static bool NeedsBot(JobStatus status) => status is JobStatus.Found or JobStatus.Analyzed or JobStatus.AutoApply;
}
