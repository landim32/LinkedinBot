namespace LinkedinBot.DTO.Models;

/// <summary>
/// SaaS: the user's current resume (one per user). The PDF lives in file storage under
/// <see cref="StorageKey"/>; <see cref="Markdown"/> is what the AI uses (the local bot reads resume.md instead).
/// </summary>
public class UserResume
{
    public Guid Id { get; set; }
    public Guid UserId { get; set; }

    /// <summary>Original file name, sanitized (only for display/download).</summary>
    public string FileName { get; set; } = string.Empty;

    /// <summary>Server-generated storage key, e.g. users/{userId}/resume/{id}.pdf.</summary>
    public string StorageKey { get; set; } = string.Empty;

    public long SizeBytes { get; set; }
    public string Sha256 { get; set; } = string.Empty;

    /// <summary>Plain text extracted from the PDF.</summary>
    public string ExtractedText { get; set; } = string.Empty;

    /// <summary>Resume in markdown (AI-generated, then optionally edited by the user).</summary>
    public string Markdown { get; set; } = string.Empty;

    /// <summary>False when the AI conversion failed and <see cref="Markdown"/> is the extracted text.</summary>
    public bool MarkdownGeneratedByAi { get; set; }

    public bool MarkdownEditedByUser { get; set; }

    public DateTime UploadedAt { get; set; }
    public DateTime UpdatedAt { get; set; }
}
