namespace LinkedinBot.DTO.Models;

/// <summary>
/// How a job posting can be applied to.
/// </summary>
public enum ApplyKind
{
    /// <summary>No pursuable apply button, or already applied.</summary>
    None,

    /// <summary>"Candidatura simplificada" — the whole application happens in a LinkedIn modal.</summary>
    EasyApply,

    /// <summary>Applying leaves LinkedIn for the employer's own career site.</summary>
    External
}

public class JobListing
{
    public string Title { get; set; } = string.Empty;
    public string Company { get; set; } = string.Empty;
    public string Location { get; set; } = string.Empty;
    public string Description { get; set; } = string.Empty;
    public string JobUrl { get; set; } = string.Empty;

    /// <summary>
    /// How this posting can be applied to. Assigned during scraping from the apply button's text —
    /// the mere presence of the apply button cannot distinguish the two kinds.
    /// </summary>
    public ApplyKind Kind { get; set; } = ApplyKind.None;

    /// <summary>Employer destination captured after the external tab opens. Null until then.</summary>
    public string? ExternalApplyUrl { get; set; }

    public bool IsEasyApply => Kind == ApplyKind.EasyApply;

    public string PostedDate { get; set; } = string.Empty;
    public string? ApplicantCount { get; set; }
}
