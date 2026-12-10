namespace LinkedinBot.DTO.Resumes;

// JSON uses the ASP.NET Core camelCase policy (constitution: no [JsonPropertyName] unless needed).

/// <summary>The logged-in user's resume. Dates are UTC.</summary>
public class ResumeInfo
{
    public long ResumeId { get; set; }

    /// <summary>Original file name, sanitized (only for display/download).</summary>
    public string FileName { get; set; } = string.Empty;

    public long SizeBytes { get; set; }

    /// <summary>Resume in Markdown: what the bot sends to the AI (the local bot reads resume.md instead).</summary>
    public string Markdown { get; set; } = string.Empty;

    /// <summary>False when the AI conversion failed and <see cref="Markdown"/> is the text extracted from the PDF.</summary>
    public bool MarkdownGeneratedByAi { get; set; }

    public bool MarkdownEditedByUser { get; set; }

    public DateTime UploadedAt { get; set; }
    public DateTime UpdatedAt { get; set; }
}

/// <summary>Body of PUT api/resume/markdown (the reviewed/edited Markdown).</summary>
public class ResumeMarkdownUpdateInfo
{
    public string Markdown { get; set; } = string.Empty;
}

/// <summary>Result of an upload: <see cref="Created"/> is false when it replaced the existing resume.</summary>
public record ResumeUploadResult(ResumeInfo Resume, bool Created);

/// <summary>The stored PDF, already decrypted. The caller disposes <see cref="Content"/>.</summary>
public record ResumeFile(Stream Content, string FileName);
