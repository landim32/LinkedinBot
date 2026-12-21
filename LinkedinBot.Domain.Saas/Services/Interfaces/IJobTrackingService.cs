using LinkedinBot.Domain.Saas.Models;
using LinkedinBot.DTO.Models;

namespace LinkedinBot.Domain.Saas.Services.Interfaces;

/// <summary>
/// Cloud bot: moves each job of the current user through the status flow (<see cref="JobStatusFlow"/>), recording
/// every change with reason, score and time.
/// </summary>
public interface IJobTrackingService
{
    /// <summary>The job already tracked for this URL, or a new one in <see cref="JobStatus.Found"/>.</summary>
    Task<UserJob> TrackFoundAsync(JobListing listing, long searchPreferenceId);

    /// <summary>Found → Analyzed, with the analyzer's verdict for the search's threshold and the AI result.</summary>
    /// <exception cref="InvalidJobTransitionException">The job is not Found.</exception>
    Task RecordAnalysisAsync(UserJob job, bool shouldApply, CompatibilityResult compatibility);

    /// <summary>Analyzed → the status of the routing decision (Incompatible, AutoApply or ManualPending).</summary>
    /// <exception cref="InvalidJobTransitionException">The job is not Analyzed.</exception>
    Task RecordDecisionAsync(UserJob job, CloudJobDecision decision);

    /// <summary>AutoApply → Applied, or ManualPending when the bot could not complete the form (the user applies).</summary>
    /// <exception cref="InvalidJobTransitionException">The job is not AutoApply.</exception>
    Task RecordApplicationAsync(UserJob job, bool applied);

    /// <summary>
    /// A run failed on the job: counts the attempt and, at <see cref="UserJob.MAX_PROCESSING_ATTEMPTS"/>, moves it to
    /// Failed with a fixed reason. Before that the job keeps its status and is picked up again by a later run.
    /// </summary>
    Task RecordErrorAsync(UserJob job);
}
