using LinkedinBot.Domain.Saas.Models;
using LinkedinBot.DTO.Models;

namespace LinkedinBot.Domain.Saas.Services.Interfaces;

/// <summary>
/// Cloud bot: moves each job of the current user through the status flow (<see cref="JobStatusFlow"/>), recording
/// every change with reason, score and time.
/// </summary>
public interface IJobTrackingService
{
    /// <summary>The job already tracked for this URL, or null.</summary>
    Task<UserJob?> FindAsync(string jobUrl);

    /// <summary>The job already tracked for this URL, or a new one in <see cref="JobStatus.Found"/>.</summary>
    Task<UserJob> TrackFoundAsync(JobListing listing, long searchPreferenceId);

    /// <summary>Found → Analyzed, with the analyzer's verdict for the search's threshold and the AI result.</summary>
    /// <exception cref="InvalidJobTransitionException">The job is not Found.</exception>
    Task RecordAnalysisAsync(UserJob job, bool shouldApply, CompatibilityResult compatibility);

    /// <summary>
    /// Analyzed → the status of the routing decision (Incompatible, AutoApply or ManualPending); also
    /// AutoApply → ManualPending when a job left half-way turns out to be external.
    /// </summary>
    /// <exception cref="InvalidJobTransitionException">Neither case.</exception>
    Task RecordDecisionAsync(UserJob job, CloudJobDecision decision);

    /// <summary>
    /// How to apply could not be read: counts the attempt, keeping the status, and at
    /// <see cref="UserJob.MAX_PROCESSING_ATTEMPTS"/> moves to ManualPending.
    /// </summary>
    /// <exception cref="InvalidJobTransitionException">The job is not Analyzed nor AutoApply.</exception>
    Task RecordUnknownApplyKindAsync(UserJob job);

    /// <summary>
    /// Records how the Easy Apply attempt of an AutoApply job ended: Applied; ManualPending with the reason code, the
    /// step, the unanswered questions and the draft warning; or, for a technical error, one more attempt
    /// (<see cref="RecordErrorAsync"/>).
    /// </summary>
    /// <exception cref="InvalidJobTransitionException">The job is not AutoApply.</exception>
    Task RecordApplicationAsync(UserJob job, EasyApplyResult result);

    /// <summary>
    /// A run failed on the job: counts the attempt and, at <see cref="UserJob.MAX_PROCESSING_ATTEMPTS"/>, moves it to
    /// Failed (or, when it was already AutoApply, to ManualPending, since the job is compatible) with a fixed reason.
    /// Before that the job keeps its status and is picked up again by a later run.
    /// </summary>
    Task RecordErrorAsync(UserJob job);
}
