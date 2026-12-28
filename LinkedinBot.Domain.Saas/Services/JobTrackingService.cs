using System.Globalization;
using System.Text;
using System.Text.Json;
using LinkedinBot.Domain.Saas.Models;
using LinkedinBot.Domain.Saas.Repositories.Interfaces;
using LinkedinBot.Domain.Saas.Services.Interfaces;
using LinkedinBot.DTO.Models;
using Microsoft.Extensions.Logging;

namespace LinkedinBot.Domain.Saas.Services;

/// <summary>
/// The status flow of the current user's jobs (constitution, Principle IV: the decisions live in Domain; the cloud
/// cycle in Infra only reports what happened in the browser).
/// </summary>
public class JobTrackingService : IJobTrackingService
{
    private readonly IUserJobRepository _jobs;
    private readonly ILogger<JobTrackingService> _logger;

    public JobTrackingService(IUserJobRepository jobs, ILogger<JobTrackingService> logger)
    {
        _jobs = jobs;
        _logger = logger;
    }

    public Task<UserJob?> FindAsync(string jobUrl) =>
        _jobs.GetByUrlAsync(Truncate(jobUrl, UserJob.JOB_URL_MAX_LENGTH)!);

    public async Task<UserJob> TrackFoundAsync(JobListing listing, long searchPreferenceId)
    {
        ArgumentNullException.ThrowIfNull(listing);

        var jobUrl = Truncate(listing.JobUrl, UserJob.JOB_URL_MAX_LENGTH)!;
        if (await _jobs.GetByUrlAsync(jobUrl) is { } existing)
            return existing;

        var now = DateTime.UtcNow;
        var job = new UserJob
        {
            SearchPreferenceId = searchPreferenceId,
            JobUrl = jobUrl,
            Title = Truncate(listing.Title, UserJob.TITLE_MAX_LENGTH)!,
            Company = Truncate(listing.Company, UserJob.COMPANY_MAX_LENGTH)!,
            Location = Truncate(listing.Location, UserJob.LOCATION_MAX_LENGTH)!,
            Description = Truncate(listing.Description, UserJob.DESCRIPTION_MAX_LENGTH),
            Status = JobStatus.Found,
            Reason = UserJob.REASON_FOUND,
            FoundAt = now,
            UpdatedAt = now
        };
        await _jobs.InsertAsync(job, new JobStatusTransition { ToStatus = JobStatus.Found, Reason = job.Reason, CreatedAt = now });
        return job;
    }

    public Task RecordAnalysisAsync(UserJob job, bool shouldApply, CompatibilityResult compatibility)
    {
        ArgumentNullException.ThrowIfNull(job);
        ArgumentNullException.ThrowIfNull(compatibility);
        EnsureCanTransition(job, JobStatus.Analyzed);

        var now = DateTime.UtcNow;
        return ChangeStatusAsync(job, JobStatus.Analyzed, compatibility.Reasoning, now, j =>
        {
            j.ShouldApply = shouldApply;
            j.ConfidenceScore = compatibility.ConfidenceScore;
            j.AiMessage = Truncate(compatibility.Reasoning, UserJob.AI_MESSAGE_MAX_LENGTH);
            j.KeyMatchingSkills = ToJson(compatibility.KeyMatchingSkills);
            j.MissingRequirements = ToJson(compatibility.MissingRequirements);
            j.AnalyzedAt = now;
        });
    }

    public Task RecordDecisionAsync(UserJob job, CloudJobDecision decision)
    {
        ArgumentNullException.ThrowIfNull(job);
        ArgumentNullException.ThrowIfNull(decision);
        // A job left in AutoApply may turn out to be external: it then waits for the user.
        var stillExternal = job.Status == JobStatus.AutoApply && decision.Status == JobStatus.ManualPending;
        if (job.Status != JobStatus.Analyzed && !stillExternal)
            throw new InvalidJobTransitionException(job.UserJobId, job.Status, decision.Status);

        return ChangeStatusAsync(job, decision.Status, decision.Reason, DateTime.UtcNow,
            j =>
            {
                j.PendingReasonCode = decision.PendingReasonCode;
                if (decision.PendingReasonCode == PendingReasonCode.ExternalApplication)
                    j.ExternalApplyUrl = ExternalApplyUrl.Normalize(decision.ExternalApplyUrl);
            });
    }

    public async Task RecordUnknownApplyKindAsync(UserJob job)
    {
        ArgumentNullException.ThrowIfNull(job);
        if (job.Status is not (JobStatus.Analyzed or JobStatus.AutoApply))
            throw new InvalidJobTransitionException(job.UserJobId, job.Status, JobStatus.ManualPending);

        var now = DateTime.UtcNow;
        var attempts = job.ProcessingAttempts + 1;
        if (attempts >= UserJob.MAX_PROCESSING_ATTEMPTS)
        {
            // Compatible, so it is not given up as Failed: the user checks it.
            await ChangeStatusAsync(job, JobStatus.ManualPending, UserJob.REASON_APPLY_KIND_UNKNOWN, now, j =>
            {
                j.ProcessingAttempts = attempts;
                j.PendingReasonCode = PendingReasonCode.UnknownApplyKind;
            });
            return;
        }

        job.ProcessingAttempts = attempts;
        job.UpdatedAt = now;
        await _jobs.UpdateAsync(job);
        _logger.LogInformation("Job {UserJobId}: apply kind unknown (attempt {Attempt} of {Max}), it stays {Status}.",
            job.UserJobId, attempts, UserJob.MAX_PROCESSING_ATTEMPTS, job.Status);
    }

    public Task RecordApplicationAsync(UserJob job, EasyApplyResult result)
    {
        ArgumentNullException.ThrowIfNull(job);
        ArgumentNullException.ThrowIfNull(result);
        var applied = result.Outcome == EasyApplyOutcome.Applied;
        if (job.Status != JobStatus.AutoApply)
            throw new InvalidJobTransitionException(job.UserJobId, job.Status, applied ? JobStatus.Applied : JobStatus.ManualPending);

        var now = DateTime.UtcNow;
        return result.Outcome switch
        {
            EasyApplyOutcome.Applied =>
                ChangeStatusAsync(job, JobStatus.Applied, UserJob.REASON_APPLIED, now, j => j.AppliedAt = now),
            EasyApplyOutcome.TechnicalError => RecordErrorAsync(job, discardUnconfirmed: !result.DiscardConfirmed),
            // The reason already asks the user to check LinkedIn: no draft warning.
            EasyApplyOutcome.SubmissionUnconfirmed => ChangeStatusAsync(job, JobStatus.ManualPending,
                UserJob.REASON_SUBMISSION_UNCONFIRMED, now,
                j => j.PendingReasonCode = PendingReasonCode.SubmissionUnconfirmed),
            EasyApplyOutcome.UnrecognizedStep => GiveUpAsync(job, result,
                PendingReasonCode.UnrecognizedStep, UserJob.REASON_UNRECOGNIZED_STEP, now),
            EasyApplyOutcome.AnswersRejected => GiveUpAsync(job, result,
                PendingReasonCode.AnswersRejected, UserJob.REASON_ANSWERS_REJECTED, now),
            EasyApplyOutcome.StepLimitReached => GiveUpAsync(job, result,
                PendingReasonCode.StepLimitReached, UserJob.REASON_STEP_LIMIT, now),
            _ => throw new ArgumentOutOfRangeException(nameof(result), result.Outcome, "Unknown Easy Apply outcome.")
        };
    }

    public Task RecordErrorAsync(UserJob job)
    {
        ArgumentNullException.ThrowIfNull(job);
        return RecordErrorAsync(job, discardUnconfirmed: false);
    }

    private async Task RecordErrorAsync(UserJob job, bool discardUnconfirmed)
    {
        if (!JobStatusFlow.NeedsBot(job.Status))
            return; // already decided (e.g. the error came after the status was saved)

        var now = DateTime.UtcNow;
        var attempts = job.ProcessingAttempts + 1;
        if (attempts >= UserJob.MAX_PROCESSING_ATTEMPTS)
        {
            if (job.Status != JobStatus.AutoApply)
            {
                await ChangeStatusAsync(job, JobStatus.Failed, UserJob.REASON_ERROR, now, j => j.ProcessingAttempts = attempts);
                return;
            }

            // Already known to be compatible: the user can still apply.
            await ChangeStatusAsync(job, JobStatus.ManualPending,
                WithDraftWarning(UserJob.REASON_REPEATED_ERROR, discardUnconfirmed), now, j =>
                {
                    j.ProcessingAttempts = attempts;
                    j.PendingReasonCode = PendingReasonCode.RepeatedTechnicalError;
                    j.DiscardUnconfirmed = discardUnconfirmed;
                });
            return;
        }

        job.ProcessingAttempts = attempts;
        job.UpdatedAt = now;
        await _jobs.UpdateAsync(job);
        _logger.LogInformation("Job {UserJobId} failed (attempt {Attempt} of {Max}): it stays {Status} for the next run.",
            job.UserJobId, attempts, UserJob.MAX_PROCESSING_ATTEMPTS, job.Status);
    }

    private Task GiveUpAsync(UserJob job, EasyApplyResult result, PendingReasonCode code, string reasonFormat, DateTime now)
    {
        var discardUnconfirmed = !result.DiscardConfirmed;
        var reason = WithDraftWarning(string.Format(CultureInfo.InvariantCulture, reasonFormat, result.Step), discardUnconfirmed);

        return ChangeStatusAsync(job, JobStatus.ManualPending, reason, now, j =>
        {
            j.PendingReasonCode = code;
            j.PendingStep = result.Step;
            j.DiscardUnconfirmed = discardUnconfirmed;
        }, ToUnanswered(result.Questions));
    }

    private static string WithDraftWarning(string reason, bool discardUnconfirmed) =>
        discardUnconfirmed ? $"{reason} {UserJob.DRAFT_WARNING}" : reason;

    /// <summary>
    /// The form's texts come from third parties: collapsed, without control characters and cut to the column limits,
    /// so they can never make saving the pending job fail.
    /// </summary>
    private static List<JobUnansweredQuestion> ToUnanswered(IReadOnlyList<FormQuestion> questions) =>
        questions
            .Select(q => (Text: Clean(q.Text, JobUnansweredQuestion.QUESTION_MAX_LENGTH), q.Type, q.Options))
            .Where(q => q.Text.Length > 0)
            .DistinctBy(q => (q.Text, q.Type))
            .Take(JobUnansweredQuestion.MAX_PER_JOB)
            .Select((q, index) =>
            {
                var options = q.Options
                    .Select(o => Clean(o, JobUnansweredQuestion.OPTION_MAX_LENGTH))
                    .Where(o => o.Length > 0)
                    .Distinct()
                    .Take(JobUnansweredQuestion.MAX_OPTIONS)
                    .ToList();

                return new JobUnansweredQuestion
                {
                    Position = index + 1,
                    Question = q.Text,
                    FieldType = q.Type,
                    Options = options.Count > 0 ? JsonSerializer.Serialize(options) : null
                };
            })
            .ToList();

    private static string Clean(string? value, int maxLength)
    {
        var text = new StringBuilder();
        var space = false;
        // Runes: an emoji is never cut in half and a lone surrogate becomes U+FFFD.
        foreach (var rune in (value ?? string.Empty).EnumerateRunes())
        {
            if (Rune.IsWhiteSpace(rune) || Rune.IsControl(rune))
            {
                space = text.Length > 0;
                continue;
            }

            if (text.Length + rune.Utf16SequenceLength + (space ? 1 : 0) > maxLength)
                break;
            if (space)
                text.Append(' ');
            space = false;
            text.Append(rune.ToString());
        }

        return text.ToString();
    }

    private async Task ChangeStatusAsync(UserJob job, JobStatus to, string? reason, DateTime now, Action<UserJob>? apply = null,
        IReadOnlyList<JobUnansweredQuestion>? questions = null)
    {
        EnsureCanTransition(job, to);

        var from = job.Status;
        reason = Truncate(reason, UserJob.REASON_MAX_LENGTH);
        apply?.Invoke(job);
        job.Status = to;
        job.Reason = reason;
        job.UpdatedAt = now;

        // The repository restores the job if saving fails, so a failed save never leaves a half-changed job behind.
        await _jobs.UpdateAsync(job, new JobStatusTransition
        {
            UserJobId = job.UserJobId,
            FromStatus = from,
            ToStatus = to,
            Reason = reason,
            Score = job.ConfidenceScore,
            CreatedAt = now
        }, questions);
        _logger.LogDebug("Job {UserJobId}: {From} → {To}.", job.UserJobId, from, to);
    }

    private static void EnsureCanTransition(UserJob job, JobStatus to)
    {
        if (!JobStatusFlow.CanTransition(job.Status, to))
            throw new InvalidJobTransitionException(job.UserJobId, job.Status, to);
    }

    private static string? ToJson(List<string>? values) =>
        values is { Count: > 0 } ? Truncate(JsonSerializer.Serialize(values), UserJob.SKILLS_MAX_LENGTH) : null;

    private static string? Truncate(string? value, int maxLength) =>
        value is null || value.Length <= maxLength ? value : value[..maxLength];
}
