namespace LinkedinBot.DTO.Models;

/// <summary>
/// SaaS: a job as tracked for one user (table saas.job_history). Extends the local bot's
/// <see cref="JobHistoryEntry"/> (unchanged) with the owner, the search that found it and the status flow
/// <c>Found → Analyzed → Incompatible | AutoApply | ManualPending → Applied | Failed</c>.
/// <see cref="JobHistoryEntry.AnalyzedAt"/> holds the found time until the job is analyzed.
/// </summary>
public class UserJob : JobHistoryEntry
{
    private JobStatus _jobStatus = JobStatus.Found;

    public Guid UserId { get; set; }

    /// <summary>The search that found the job (null if that search was deleted).</summary>
    public Guid? SearchPreferenceId { get; set; }

    /// <summary>Current status. Also mirrored into the inherited string <see cref="JobHistoryEntry.Status"/>.</summary>
    public JobStatus JobStatus
    {
        get => _jobStatus;
        set
        {
            _jobStatus = value;
            Status = value.ToString();
        }
    }

    /// <summary>The AI's verdict (besides the score), kept so a job can be decided in a later run. Null = not analyzed.</summary>
    public bool? IsCompatibleByAi { get; set; }

    public DateTime FoundAt { get; set; }
    public DateTime UpdatedAt { get; set; }

    /// <summary>Status of a local-bot style entry: Applied/Failed/Incompatible keep their name, Skipped (not Easy Apply) is ManualPending.</summary>
    public static JobStatus FromLegacyStatus(string? status) => status switch
    {
        nameof(ApplicationStatus.Applied) => JobStatus.Applied,
        nameof(ApplicationStatus.Failed) => JobStatus.Failed,
        nameof(ApplicationStatus.Incompatible) => JobStatus.Incompatible,
        nameof(ApplicationStatus.Skipped) => JobStatus.ManualPending,
        _ => Enum.TryParse<JobStatus>(status, out var parsed) ? parsed : JobStatus.Found
    };
}

/// <summary>Status flow of a job in the SaaS (issue #11).</summary>
public enum JobStatus
{
    /// <summary>Encontrada: collected by a search, not analyzed yet.</summary>
    Found,
    /// <summary>Analisada: the AI scored it.</summary>
    Analyzed,
    /// <summary>Incompatível: below the search's threshold (final).</summary>
    Incompatible,
    /// <summary>AutoAplicar: compatible Easy Apply job, the bot will apply.</summary>
    AutoApply,
    /// <summary>ManualPendente: compatible, but the user must apply (external site, unrecognized form).</summary>
    ManualPending,
    /// <summary>Aplicada (final).</summary>
    Applied,
    /// <summary>Falhou (final).</summary>
    Failed
}

/// <summary>SaaS: one status change of a <see cref="UserJob"/> (reason, AI score, when).</summary>
public class JobStatusTransition
{
    public long Id { get; set; }
    public int JobId { get; set; }
    public Guid UserId { get; set; }

    /// <summary>Null for the first status of the job.</summary>
    public JobStatus? FromStatus { get; set; }
    public JobStatus ToStatus { get; set; }
    public string? Reason { get; set; }
    public double? Score { get; set; }
    public DateTime At { get; set; }
}
