namespace LinkedinBot.Domain.Saas.Models;

/// <summary>
/// Why a job is waiting for the user (<see cref="JobStatus.ManualPending"/>). Stored as integer; the name is the
/// stable code of the API, so clients do not depend on the reason's text.
/// </summary>
public enum PendingReasonCode
{
    ExternalApplication = 1,
    UnrecognizedStep = 2,
    AnswersRejected = 3,
    StepLimitReached = 4,
    RepeatedTechnicalError = 5,
    SubmissionUnconfirmed = 6,

    /// <summary>The bot could not tell how to apply (Easy Apply or external site).</summary>
    UnknownApplyKind = 7
}
