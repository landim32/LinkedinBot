using LinkedinBot.DTO.Resumes;

namespace LinkedinBot.Domain.Saas.Services.Interfaces;

/// <summary>The current user's resume: PDF upload (text + AI markdown), markdown review, download and removal.</summary>
public interface IResumeService
{
    /// <summary>Validates the PDF by its content (not by name/content type), extracts the text and converts it to markdown.</summary>
    Task<ResumeUploadResult> UploadAsync(Stream? content, long length, string? fileName, CancellationToken cancellationToken = default);

    Task<ResumeInfo> GetAsync();
    Task<ResumeInfo> UpdateMarkdownAsync(ResumeMarkdownUpdateInfo info);

    /// <summary>Re-runs the AI conversion (e.g. it failed on upload); discards manual edits.</summary>
    Task<ResumeInfo> RegenerateMarkdownAsync(CancellationToken cancellationToken = default);

    Task<ResumeFile> OpenFileAsync(CancellationToken cancellationToken = default);
    Task DeleteAsync(CancellationToken cancellationToken = default);
}
