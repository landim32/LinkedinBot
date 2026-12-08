using LinkedinBot.DTO.Models;

namespace LinkedinBot.DTO.Resumes;

public record ResumeInfo(
    Guid Id,
    string FileName,
    long SizeBytes,
    string Markdown,
    bool MarkdownGeneratedByAi,
    bool MarkdownEditedByUser,
    DateTime UploadedAt,
    DateTime UpdatedAt)
{
    public static ResumeInfo From(UserResume r) => new(
        r.Id, r.FileName, r.SizeBytes, r.Markdown, r.MarkdownGeneratedByAi, r.MarkdownEditedByUser, r.UploadedAt, r.UpdatedAt);
}

public record ResumeMarkdownUpdateInfo(string Markdown);

/// <summary>Result of an upload: <see cref="Created"/> is false when it replaced an existing resume.</summary>
public record ResumeUploadResult(ResumeInfo Resume, bool Created);

/// <summary>The stored PDF, opened for reading. The caller disposes <see cref="Content"/>.</summary>
public record ResumeFile(Stream Content, string FileName);
