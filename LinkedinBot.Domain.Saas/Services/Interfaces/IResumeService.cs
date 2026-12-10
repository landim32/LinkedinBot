using LinkedinBot.DTO.Resumes;

namespace LinkedinBot.Domain.Saas.Services.Interfaces;

/// <summary>
/// The logged-in user's resume: PDF upload (text extraction + AI Markdown), Markdown review/edit, download and
/// removal. No resume → NotFoundException (404).
/// </summary>
public interface IResumeService
{
    /// <summary>
    /// Validates the PDF by its content (not by name/content type), extracts the text and converts it to Markdown.
    /// No file → 400; too large → 413; not a PDF → 415; unreadable/no text/too many pages → 422; concurrent first
    /// upload → 409. If the AI fails, the extracted text is kept as the Markdown.
    /// </summary>
    Task<ResumeUploadResult> UploadAsync(Stream? content, long length, string? fileName, CancellationToken cancellationToken = default);

    Task<ResumeInfo> GetAsync();

    /// <summary>Invalid Markdown → ValidationException (400).</summary>
    Task<ResumeInfo> UpdateMarkdownAsync(ResumeMarkdownUpdateInfo info);

    /// <summary>Re-runs the AI conversion (e.g. it failed on upload); discards manual edits. AI down → 503.</summary>
    Task<ResumeInfo> RegenerateMarkdownAsync(CancellationToken cancellationToken = default);

    Task<ResumeFile> OpenFileAsync(CancellationToken cancellationToken = default);

    Task DeleteAsync(CancellationToken cancellationToken = default);
}
