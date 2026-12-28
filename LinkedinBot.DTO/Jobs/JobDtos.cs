namespace LinkedinBot.DTO.Jobs;

// JSON uses the ASP.NET Core camelCase policy (constitution: no [JsonPropertyName] unless needed).

/// <summary>
/// Query of GET api/jobs. <see cref="Status"/>: one or more of Found, Analyzed, Incompatible, AutoApply,
/// ManualPending, Applied, Failed, comma separated (case-insensitive). Empty = every status.
/// </summary>
public class JobQueryInfo
{
    public string? Status { get; set; }
    public long? SearchPreferenceId { get; set; }
    public int Page { get; set; } = 1;
    public int PageSize { get; set; } = 20;
}

/// <summary>A page of results and the total across every page.</summary>
public class PagedResultInfo<T>
{
    public List<T> Items { get; set; } = [];
    public int Total { get; set; }
    public int Page { get; set; }
    public int PageSize { get; set; }
}

/// <summary>
/// A job of the logged-in user. <see cref="Status"/>: Found, Analyzed, Incompatible, AutoApply, ManualPending, Applied
/// or Failed. <see cref="Reason"/> is a fixed message or the AI's reasoning, never an exception message. Dates are UTC.
/// </summary>
public class UserJobInfo
{
    public long UserJobId { get; set; }

    /// <summary>Null when the search that found it was deleted.</summary>
    public long? SearchPreferenceId { get; set; }

    public string JobUrl { get; set; } = string.Empty;
    public string Title { get; set; } = string.Empty;
    public string Company { get; set; } = string.Empty;
    public string Location { get; set; } = string.Empty;
    public string Status { get; set; } = string.Empty;
    public string? Reason { get; set; }

    /// <summary>
    /// Stable code of why the job waits for the user: ExternalApplication, UnrecognizedStep, AnswersRejected,
    /// StepLimitReached, RepeatedTechnicalError or SubmissionUnconfirmed or UnknownApplyKind. Null when it never did.
    /// </summary>
    public string? PendingReasonCode { get; set; }

    /// <summary>Easy Apply step where the bot stopped, starting at 1.</summary>
    public int? PendingStep { get; set; }

    /// <summary>A draft of the application may have been left on LinkedIn.</summary>
    public bool DiscardUnconfirmed { get; set; }

    /// <summary>
    /// Where to apply on the employer's site (third-party address). Null when the job is not external or it could not be
    /// read: use <see cref="JobUrl"/>.
    /// </summary>
    public string? ExternalApplyUrl { get; set; }

    public double? ConfidenceScore { get; set; }
    public string? AiMessage { get; set; }
    public List<string> KeyMatchingSkills { get; set; } = [];
    public List<string> MissingRequirements { get; set; } = [];
    public DateTime FoundAt { get; set; }
    public DateTime? AnalyzedAt { get; set; }
    public DateTime? AppliedAt { get; set; }
    public DateTime UpdatedAt { get; set; }
}

/// <summary>A job with its description and every status change, oldest first.</summary>
public class UserJobDetailInfo : UserJobInfo
{
    public string? Description { get; set; }
    public List<JobStatusTransitionInfo> Transitions { get; set; } = [];

    /// <summary>Questions the bot could not answer, in the form's order.</summary>
    public List<UnansweredQuestionInfo> UnansweredQuestions { get; set; } = [];
}

/// <summary>
/// An unanswered form question. <see cref="FieldType"/>: Text, Number, LongText, Select, SingleChoice or Unknown.
/// </summary>
public class UnansweredQuestionInfo
{
    public string Question { get; set; } = string.Empty;
    public string FieldType { get; set; } = string.Empty;
    public List<string> Options { get; set; } = [];
}

/// <summary>One status change: <see cref="FromStatus"/> is null for the first one. <see cref="Score"/> is the AI score at that moment.</summary>
public class JobStatusTransitionInfo
{
    public string? FromStatus { get; set; }
    public string ToStatus { get; set; } = string.Empty;
    public string? Reason { get; set; }
    public double? Score { get; set; }
    public DateTime CreatedAt { get; set; }
}
