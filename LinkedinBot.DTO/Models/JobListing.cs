namespace LinkedinBot.DTO.Models;

/// <summary>How a job posting can be applied to (read from the apply button's text).</summary>
public enum ApplyKind
{
    /// <summary>No apply button recognized (closed posting, page not loaded).</summary>
    None = 0,

    /// <summary>"Candidatura simplificada": the whole application happens on LinkedIn.</summary>
    EasyApply = 1,

    /// <summary>The application happens on the employer's own site.</summary>
    External = 2
}

public class JobListing
{
    public string Title { get; set; } = string.Empty;
    public string Company { get; set; } = string.Empty;
    public string Location { get; set; } = string.Empty;
    public string Description { get; set; } = string.Empty;
    public string JobUrl { get; set; } = string.Empty;
    public ApplyKind Kind { get; set; } = ApplyKind.None;
    public bool IsEasyApply => Kind == ApplyKind.EasyApply;
    public string PostedDate { get; set; } = string.Empty;
    public string? ApplicantCount { get; set; }
}
