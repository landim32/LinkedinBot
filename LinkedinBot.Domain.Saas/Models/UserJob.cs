using LinkedinBot.DTO.Models;

namespace LinkedinBot.Domain.Saas.Models;

/// <summary>
/// SaaS: a job as tracked for one user (table saas.user_jobs). Same data as the local bot's
/// <see cref="JobHistoryEntry"/> (which stays unchanged), plus the owner and a typed status.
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

    // Reasons written by the cloud bot (shown by the panel): fixed messages, never an exception message.
    public const string REASON_NOT_EASY_APPLY = "Not an Easy Apply job: external applications are sent by the user.";
    public const string REASON_APPLY_FAILED = "The Easy Apply form could not be completed.";
    public const string REASON_ERROR = "Unexpected error while processing the job.";
    public const string REASON_AI_UNREADABLE = "The AI analysis could not be read.";

    public long UserJobId { get; set; }
    public long UserId { get; set; }
    public string JobUrl { get; set; } = string.Empty;
    public string Title { get; set; } = string.Empty;
    public string Company { get; set; } = string.Empty;
    public string Location { get; set; } = string.Empty;
    public string? Description { get; set; }
    public ApplicationStatus Status { get; set; }
    public string? Reason { get; set; }
    public double? ConfidenceScore { get; set; }
    public string? AiMessage { get; set; }
    public string? KeyMatchingSkills { get; set; }
    public string? MissingRequirements { get; set; }
    public DateTime AnalyzedAt { get; set; }
    public DateTime? AppliedAt { get; set; }
}
