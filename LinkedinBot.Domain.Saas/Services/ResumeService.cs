using System.Security.Cryptography;
using System.Text;
using LinkedinBot.Domain.Saas.Services.Interfaces;
using LinkedinBot.DTO.Exceptions;
using LinkedinBot.DTO.Models;
using LinkedinBot.DTO.Resumes;
using LinkedinBot.Infra.Interfaces.AppServices;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace LinkedinBot.Domain.Saas.Services;

public class ResumeService : IResumeService
{
    public const int MAX_MARKDOWN_CHARACTERS = 50_000;

    private readonly IResumeAppService _repository;
    private readonly IResumeTextAppService _text;
    private readonly IFileStorageAppService _storage;
    private readonly ICurrentUserAccessor _currentUser;
    private readonly ResumeUploadSettings _settings;
    private readonly ILogger<ResumeService> _logger;

    public ResumeService(
        IResumeAppService repository,
        IResumeTextAppService text,
        IFileStorageAppService storage,
        ICurrentUserAccessor currentUser,
        IOptions<ResumeUploadSettings> settings,
        ILogger<ResumeService> logger)
    {
        _repository = repository;
        _text = text;
        _storage = storage;
        _currentUser = currentUser;
        _settings = settings.Value;
        _logger = logger;
    }

    public async Task<ResumeUploadResult> UploadAsync(
        Stream? content, long length, string? fileName, CancellationToken cancellationToken = default)
    {
        var max = _settings.MaxSizeBytes;
        if (content is null || length == 0)
            throw new BadRequestException("Send the PDF in the multipart field 'file'.");
        if (length > max)
            throw new PayloadTooLargeException($"The PDF must be at most {max / (1024 * 1024)} MB.");

        using var buffer = new MemoryStream();
        await content.CopyToAsync(buffer, cancellationToken);
        var bytes = buffer.ToArray();
        if (bytes.LongLength > max)
            throw new PayloadTooLargeException($"The PDF must be at most {max / (1024 * 1024)} MB.");

        // Check the content, not the name/content type the client claims.
        if (!IsPdf(bytes))
            throw new UnsupportedMediaTypeException("Only PDF files are accepted.");

        string extracted;
        try
        {
            extracted = _text.ExtractText(new MemoryStream(bytes, writable: false));
        }
        catch (Exception ex)
        {
            _logger.LogWarning(ex, "Could not read uploaded PDF.");
            throw new UnprocessableException("The PDF could not be read (corrupted or password protected).");
        }

        if (string.IsNullOrWhiteSpace(extracted))
            throw new UnprocessableException(
                "No text found in the PDF (is it a scanned image?). Export it from your editor as a text PDF.");

        string markdown;
        bool byAi;
        try
        {
            markdown = await _text.ConvertToMarkdownAsync(extracted, cancellationToken);
            byAi = true;
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            // Keep the upload: the user can edit the plain text or regenerate later.
            _logger.LogWarning(ex, "Resume AI conversion failed; storing extracted text.");
            markdown = extracted;
            byAi = false;
        }

        var now = DateTime.UtcNow;
        var key = $"users/{_currentUser.UserId}/resume/{Guid.NewGuid()}.pdf";
        await _storage.SaveAsync(key, new MemoryStream(bytes, writable: false), cancellationToken);

        var existing = await _repository.GetAsync();
        var resume = existing ?? new UserResume { Id = Guid.NewGuid() };
        var oldKey = existing?.StorageKey;

        resume.FileName = SafeFileName(fileName);
        resume.StorageKey = key;
        resume.SizeBytes = bytes.LongLength;
        resume.Sha256 = Convert.ToHexString(SHA256.HashData(bytes)).ToLowerInvariant();
        resume.ExtractedText = extracted;
        resume.Markdown = markdown;
        resume.MarkdownGeneratedByAi = byAi;
        resume.MarkdownEditedByUser = false;
        resume.UploadedAt = now;
        resume.UpdatedAt = now;

        try
        {
            if (existing is null)
                await _repository.AddAsync(resume);
            else
                await _repository.UpdateAsync(resume);
        }
        catch
        {
            await _storage.DeleteAsync(key, CancellationToken.None);
            throw;
        }

        if (oldKey is not null && oldKey != key)
            await _storage.DeleteAsync(oldKey, CancellationToken.None);

        _logger.LogInformation("User {UserId} uploaded a resume ({Size} bytes, AI markdown: {ByAi}).",
            _currentUser.UserId, bytes.LongLength, byAi);

        return new ResumeUploadResult(ResumeInfo.From(resume), Created: existing is null);
    }

    public async Task<ResumeInfo> GetAsync() => ResumeInfo.From(await FindAsync());

    public async Task<ResumeInfo> UpdateMarkdownAsync(ResumeMarkdownUpdateInfo info)
    {
        if (string.IsNullOrWhiteSpace(info.Markdown) || info.Markdown.Length > MAX_MARKDOWN_CHARACTERS)
            throw new ValidationException(nameof(info.Markdown), $"Required, up to {MAX_MARKDOWN_CHARACTERS} characters.");

        var resume = await FindAsync();
        resume.Markdown = info.Markdown.Trim();
        resume.MarkdownEditedByUser = true;
        resume.UpdatedAt = DateTime.UtcNow;
        await _repository.UpdateAsync(resume);
        return ResumeInfo.From(resume);
    }

    public async Task<ResumeInfo> RegenerateMarkdownAsync(CancellationToken cancellationToken = default)
    {
        var resume = await FindAsync();

        try
        {
            resume.Markdown = await _text.ConvertToMarkdownAsync(resume.ExtractedText, cancellationToken);
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            _logger.LogWarning(ex, "Resume markdown regeneration failed.");
            throw new ServiceUnavailableException("The AI could not convert the resume now. Try again later.", ex);
        }

        resume.MarkdownGeneratedByAi = true;
        resume.MarkdownEditedByUser = false;
        resume.UpdatedAt = DateTime.UtcNow;
        await _repository.UpdateAsync(resume);
        return ResumeInfo.From(resume);
    }

    public async Task<ResumeFile> OpenFileAsync(CancellationToken cancellationToken = default)
    {
        var resume = await FindAsync();
        var stream = await _storage.OpenReadAsync(resume.StorageKey, cancellationToken) ?? throw new NotFoundException();
        return new ResumeFile(stream, resume.FileName);
    }

    public async Task DeleteAsync(CancellationToken cancellationToken = default)
    {
        var resume = await FindAsync();
        await _repository.DeleteAsync(resume);
        await _storage.DeleteAsync(resume.StorageKey, cancellationToken);
    }

    private async Task<UserResume> FindAsync() =>
        await _repository.GetAsync() ?? throw new NotFoundException();

    internal static bool IsPdf(byte[] bytes)
    {
        // "%PDF-" must appear in the first 1 KB (the spec allows some leading bytes).
        var head = Encoding.ASCII.GetString(bytes, 0, Math.Min(bytes.Length, 1024));
        return head.Contains("%PDF-", StringComparison.Ordinal);
    }

    internal static string SafeFileName(string? name)
    {
        var fileName = Path.GetFileName(name ?? string.Empty);
        fileName = new string(fileName.Where(c => !char.IsControl(c) && c is not ('"' or '\\' or '/')).ToArray()).Trim();
        if (fileName.Length > 255)
            fileName = fileName[^255..];
        return string.IsNullOrWhiteSpace(fileName) ? "resume.pdf" : fileName;
    }
}
