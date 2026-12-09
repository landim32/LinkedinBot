namespace LinkedinBot.DTO.Models;

/// <summary>
/// Outcome of one assisted-fill pass over a page.
/// </summary>
public class AssistedFillResult
{
    /// <summary>Fields successfully populated.</summary>
    public int Filled { get; set; }

    /// <summary>
    /// Fields deliberately left alone because they could not be mapped to the candidate's data.
    /// This is correct behavior, not a failure.
    /// </summary>
    public int SkippedUnmappable { get; set; }

    /// <summary>Fields that were attempted but rejected the value (validation, not editable).</summary>
    public int Failed { get; set; }

    /// <summary>
    /// Elements refused because activating them was forbidden by the interaction policy.
    /// Tracked separately from <see cref="SkippedUnmappable"/> so the no-click guarantee is visible.
    /// </summary>
    public int BlockedByPolicy { get; set; }

    public void Add(AssistedFillResult other)
    {
        Filled += other.Filled;
        SkippedUnmappable += other.SkippedUnmappable;
        Failed += other.Failed;
        BlockedByPolicy += other.BlockedByPolicy;
    }
}
