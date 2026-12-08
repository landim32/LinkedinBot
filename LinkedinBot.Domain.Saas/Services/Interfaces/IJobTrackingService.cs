using LinkedinBot.DTO.Models;

namespace LinkedinBot.Domain.Saas.Services.Interfaces;

/// <summary>Cloud bot: records each job of the current user through the status flow (with reason, score and time).</summary>
public interface IJobTrackingService
{
    /// <summary>The job already tracked for this URL, or a new one in status Found.</summary>
    Task<UserJob> TrackFoundAsync(JobListing listing, Guid searchPreferenceId);

    /// <summary>Found → Analyzed with the AI result (score, reasoning, skills).</summary>
    Task RecordAnalysisAsync(UserJob job, CompatibilityResult result);

    /// <summary>Moves the job to <paramref name="to"/>.</summary>
    /// <exception cref="InvalidOperationException">The change is not allowed by <see cref="Services.JobStatusFlow"/>.</exception>
    Task TransitionAsync(UserJob job, JobStatus to, string? reason = null);
}
