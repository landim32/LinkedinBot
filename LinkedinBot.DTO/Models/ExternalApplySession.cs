namespace LinkedinBot.DTO.Models;

/// <summary>
/// One external posting being assisted. Lives in memory for the run; its durable residue is the
/// <see cref="JobHistoryEntry"/>. There is deliberately no "submitted" state — the bot can never
/// observe one, because it never presses the employer's submit control.
/// </summary>
public class ExternalApplySession
{
    public JobListing Job { get; set; } = null!;

    /// <summary>URL first reached in the assisted-fill tab.</summary>
    public string DestinationUrl { get; set; } = string.Empty;

    public DateTime OpenedAt { get; set; } = DateTime.UtcNow;

    /// <summary>Fill counts accumulated across every page filled in this tab.</summary>
    public AssistedFillResult Fill { get; set; } = new();

    /// <summary>How many pages were filled, counting self-initiated navigations.</summary>
    public int PagesFilled { get; set; }
}
