namespace LinkedinBot.Infra.Interfaces.AppServices;

/// <summary>SaaS: turns an uploaded resume PDF into text and markdown.</summary>
public interface IResumeTextAppService
{
    /// <summary>Extracts plain text. Returns an empty string when the PDF has no text layer (e.g. scanned).</summary>
    string ExtractText(Stream pdf);

    /// <summary>Converts the extracted text to markdown with the AI. Throws when the AI is unavailable.</summary>
    Task<string> ConvertToMarkdownAsync(string text, CancellationToken cancellationToken = default);
}
