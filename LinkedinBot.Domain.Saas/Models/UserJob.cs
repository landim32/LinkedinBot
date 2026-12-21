namespace LinkedinBot.Domain.Saas.Models;

/// <summary>
/// SaaS: a job as tracked for one user (table saas.user_jobs). Same data as the local bot's
/// <c>JobHistoryEntry</c> (which stays unchanged), plus the owner, the search that found it and the status flow
/// <c>Found → Analyzed → Incompatible | AutoApply | ManualPending → Applied | Failed</c> (issue #11, see
/// <see cref="JobStatusFlow"/>). Every status change is also stored as a <see cref="JobStatusTransition"/>.
/// </summary>
public class UserJob
{
    public const int JOB_URL_MAX_LENGTH = 2048;
    public const int TITLE_MAX_LENGTH = 500;
    public const int COMPANY_MAX_LENGTH = 260;
    public const int LOCATION_MAX_LENGTH = 260;
    public const int DESCRIPTION_MAX_LENGTH = 20000;
    public const int REASON_MAX_LENGTH = 2000;
    public const int AI_MESSAGE_MAX_LENGTH = 4000;
    public const int SKILLS_MAX_LENGTH = 4000;

    /// <summary>Runs that may fail on a job before it is given up as <see cref="JobStatus.Failed"/>.</summary>
    public const int MAX_PROCESSING_ATTEMPTS = 3;

    // Reasons written by the cloud bot (shown by the panel): fixed messages, never an exception message.
    // The reason of an Analyzed / Incompatible job is the AI's reasoning.
    public const string REASON_FOUND = "Found by the search.";
    public const string REASON_AUTO_APPLY = "Compatible Easy Apply job: the bot will apply.";
    public const string REASON_NOT_EASY_APPLY = "Not an Easy Apply job: external applications are sent by the user.";
    public const string REASON_APPLIED = "Applied with Easy Apply.";
    public const string REASON_APPLY_FAILED = "The bot could not complete the Easy Apply form: apply manually.";
    public const string REASON_ERROR = "Unexpected error while processing the job, on every attempt.";
    public const string REASON_AI_UNREADABLE = "The AI analysis could not be read.";

    public long UserJobId { get; set; }
    public long UserId { get; set; }

    /// <summary>The search that found the job; null when that search was deleted (the job is kept).</summary>
    public long? SearchPreferenceId { get; set; }

    public string JobUrl { get; set; } = string.Empty;
    public string Title { get; set; } = string.Empty;
    public string Company { get; set; } = string.Empty;
    public string Location { get; set; } = string.Empty;
    public string? Description { get; set; }
    public JobStatus Status { get; set; } = JobStatus.Found;

    /// <summary>Reason of the current status: a REASON_* message or the AI's reasoning, never an exception message.</summary>
    public string? Reason { get; set; }

    public double? ConfidenceScore { get; set; }

    /// <summary>
    /// The analyzer's verdict with the search's threshold (compatible and score at or above it). Meaningful from
    /// <see cref="JobStatus.Analyzed"/> on, so a job analyzed by an interrupted run is routed without a new AI call.
    /// </summary>
    public bool ShouldApply { get; set; }

    public string? AiMessage { get; set; }
    public string? KeyMatchingSkills { get; set; }
    public string? MissingRequirements { get; set; }

    /// <summary>Runs that failed on this job so far (it goes to Failed at <see cref="MAX_PROCESSING_ATTEMPTS"/>).</summary>
    public int ProcessingAttempts { get; set; }

    public DateTime FoundAt { get; set; }

    /// <summary>Null until the AI analyzes the job.</summary>
    public DateTime? AnalyzedAt { get; set; }

    public DateTime? AppliedAt { get; set; }
    public DateTime UpdatedAt { get; set; }
}
