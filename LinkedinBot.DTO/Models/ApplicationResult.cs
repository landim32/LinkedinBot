namespace LinkedinBot.DTO.Models;

public class ApplicationResult
{
    public JobListing Job { get; set; } = null!;
    public ApplicationStatus Status { get; set; }
    public string? Reason { get; set; }
    public DateTime? AppliedAt { get; set; }
}

public enum ApplicationStatus
{
    Applied,
    Skipped,
    Failed,
    Incompatible,

    /// <summary>
    /// An external application page was opened and pre-filled, but submission is the human's act.
    /// Deliberately not <see cref="Applied"/> — the bot never observes a submission.
    /// Appended last so existing persisted ordinal values keep their meaning.
    /// </summary>
    PreparedExternally
}
