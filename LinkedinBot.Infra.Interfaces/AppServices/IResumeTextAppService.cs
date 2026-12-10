namespace LinkedinBot.Infra.Interfaces.AppServices;

/// <summary>SaaS: turns an uploaded resume PDF into text and Markdown.</summary>
public interface IResumeTextAppService
{
    /// <summary>
    /// Extracts the plain text. Returns an empty string when the PDF has no text layer (e.g. scanned). Throws
    /// UnprocessableException when the PDF has too many pages or the extraction times out; any other exception
    /// means the PDF could not be read.
    /// </summary>
    Task<string> ExtractTextAsync(Stream pdf, CancellationToken cancellationToken = default);

    /// <summary>Converts the extracted text to Markdown with the AI. Throws when the AI is unavailable.</summary>
    Task<string> ConvertToMarkdownAsync(string text, CancellationToken cancellationToken = default);
}
