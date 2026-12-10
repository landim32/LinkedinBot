using System.Text;
using FluentValidation;
using LinkedinBot.Domain.Saas.Models;
using LinkedinBot.Domain.Saas.Repositories.Interfaces;
using LinkedinBot.Domain.Saas.Services.Interfaces;
using LinkedinBot.Domain.Saas.Validators;
using LinkedinBot.DTO.Exceptions;
using LinkedinBot.DTO.Models;
using LinkedinBot.DTO.Resumes;
using LinkedinBot.Infra.Interfaces.AppServices;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace LinkedinBot.Domain.Saas.Services;

/// <summary>
/// The logged-in user's resume. Everything that holds resume content (file name, extracted text, Markdown and the
/// PDF in file storage) is encrypted with <see cref="IUserDataProtector"/>, bound to the user. Logs never carry
/// resume content (constitution, Principle V).
/// </summary>
public class ResumeService : IResumeService
{
    public const string PURPOSE_FILE_NAME = "resume.file-name";
    public const string PURPOSE_EXTRACTED_TEXT = "resume.extracted-text";
    public const string PURPOSE_MARKDOWN = "resume.markdown";
    public const string PURPOSE_PDF = "resume.pdf";

    public const string NOT_FOUND = "Resume not found.";
    public const string FILE_REQUIRED = "Send the PDF in the multipart field 'file'.";
    public const string ONLY_PDF = "Only PDF files are accepted.";
    public const string UNREADABLE_PDF = "The PDF could not be read (corrupted or password protected).";
    public const string NO_TEXT = "No text found in the PDF (is it a scanned image?). Export it from your editor as a text PDF.";
    public const string TOO_MUCH_TEXT = "The PDF has too much text for a resume.";
    public const string AI_UNAVAILABLE = "The AI could not convert the resume now. Try again later.";

    private readonly IResumeRepository _repository;
    private readonly IResumeTextAppService _text;
    private readonly IFileStorageAppService _storage;
    private readonly IUserDataProtector _protector;
    private readonly ICurrentUserAccessor _currentUser;
    private readonly IValidator<ResumeMarkdownUpdateInfo> _validator;
    private readonly ResumeUploadSettings _settings;
    private readonly ILogger<ResumeService> _logger;

    public ResumeService(
        IResumeRepository repository,
        IResumeTextAppService text,
        IFileStorageAppService storage,
        IUserDataProtector protector,
        ICurrentUserAccessor currentUser,
        IValidator<ResumeMarkdownUpdateInfo> validator,
        IOptions<ResumeUploadSettings> settings,
        ILogger<ResumeService> logger)
    {
        _repository = repository;
        _text = text;
        _storage = storage;
        _protector = protector;
        _currentUser = currentUser;
        _validator = validator;
        _settings = settings.Value;
        _logger = logger;
    }

    public async Task<ResumeUploadResult> UploadAsync(
        Stream? content, long length, string? fileName, CancellationToken cancellationToken = default)
    {
        var userId = _currentUser.UserId;
        if (userId <= 0)
            throw new UnauthorizedException();

        var bytes = await ReadPdfAsync(content, length, cancellationToken);
        var extracted = await ExtractTextAsync(bytes, cancellationToken);

        string markdown;
        bool byAi;
        try
        {
            markdown = Limit(await _text.ConvertToMarkdownAsync(extracted, cancellationToken));
            byAi = true;
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            // Keep the upload: the user can edit the plain text or regenerate later. The exception is logged
            // without its message, which could quote the resume.
            _logger.LogWarning("Resume AI conversion failed for user {UserId} ({ErrorType}); storing the extracted text.",
                userId, ex.GetType().Name);
            markdown = Limit(extracted);
            byAi = false;
        }

        // New key per upload: the old file is removed only after the database points to the new one.
        var key = $"users/{userId}/resume/{Guid.NewGuid():N}.pdf";
        await _storage.SaveAsync(key, new MemoryStream(_protector.Protect(userId, PURPOSE_PDF, bytes), writable: false),
            cancellationToken);

        var existing = await _repository.GetAsync();
        var resume = existing ?? new UserResume { UserId = userId };
        var oldKey = existing?.StorageKey;
        var now = DateTime.UtcNow;

        resume.EncryptedFileName = _protector.Protect(userId, PURPOSE_FILE_NAME, SafeFileName(fileName));
        resume.StorageKey = key;
        resume.SizeBytes = bytes.LongLength;
        resume.EncryptedExtractedText = _protector.Protect(userId, PURPOSE_EXTRACTED_TEXT, extracted);
        resume.EncryptedMarkdown = _protector.Protect(userId, PURPOSE_MARKDOWN, markdown);
        resume.MarkdownGeneratedByAi = byAi;
        resume.MarkdownEditedByUser = false;
        resume.UploadedAt = now;
        resume.UpdatedAt = now;

        try
        {
            if (existing is null)
                await _repository.InsertAsync(resume);
            else
                await _repository.UpdateAsync(resume);
        }
        catch
        {
            // Includes the ConflictException of two concurrent first uploads: the losing file is removed.
            await _storage.DeleteAsync(key, CancellationToken.None);
            throw;
        }

        if (oldKey is not null && oldKey != key)
            await _storage.DeleteAsync(oldKey, CancellationToken.None);

        _logger.LogInformation("Resume {ResumeId} uploaded for user {UserId} ({Size} bytes, AI Markdown: {ByAi}).",
            resume.ResumeId, userId, bytes.LongLength, byAi);

        return new ResumeUploadResult(ToInfo(resume), Created: existing is null);
    }

    public async Task<ResumeInfo> GetAsync() => ToInfo(await FindAsync());

    public async Task<ResumeInfo> UpdateMarkdownAsync(ResumeMarkdownUpdateInfo info)
    {
        await _validator.ValidateOrThrowAsync(info);
        var resume = await FindAsync();

        resume.EncryptedMarkdown = _protector.Protect(resume.UserId, PURPOSE_MARKDOWN, info.Markdown.Trim());
        resume.MarkdownEditedByUser = true;
        resume.UpdatedAt = DateTime.UtcNow;
        await _repository.UpdateAsync(resume);

        _logger.LogInformation("Resume {ResumeId} Markdown edited by user {UserId}.", resume.ResumeId, resume.UserId);
        return ToInfo(resume);
    }

    public async Task<ResumeInfo> RegenerateMarkdownAsync(CancellationToken cancellationToken = default)
    {
        var resume = await FindAsync();
        var extracted = _protector.Unprotect(resume.UserId, PURPOSE_EXTRACTED_TEXT, resume.EncryptedExtractedText);

        string markdown;
        try
        {
            markdown = Limit(await _text.ConvertToMarkdownAsync(extracted, cancellationToken));
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            _logger.LogWarning("Resume Markdown regeneration failed for user {UserId} ({ErrorType}).",
                resume.UserId, ex.GetType().Name);
            throw new ServiceUnavailableException(AI_UNAVAILABLE);
        }

        resume.EncryptedMarkdown = _protector.Protect(resume.UserId, PURPOSE_MARKDOWN, markdown);
        resume.MarkdownGeneratedByAi = true;
        resume.MarkdownEditedByUser = false;
        resume.UpdatedAt = DateTime.UtcNow;
        await _repository.UpdateAsync(resume);

        _logger.LogInformation("Resume {ResumeId} Markdown regenerated for user {UserId}.", resume.ResumeId, resume.UserId);
        return ToInfo(resume);
    }

    public async Task<ResumeFile> OpenFileAsync(CancellationToken cancellationToken = default)
    {
        var resume = await FindAsync();

        byte[] encrypted;
        await using (var stream = await _storage.OpenReadAsync(resume.StorageKey, cancellationToken)
            ?? throw new NotFoundException(NOT_FOUND))
        {
            using var buffer = new MemoryStream();
            await stream.CopyToAsync(buffer, cancellationToken);
            encrypted = buffer.ToArray();
        }

        var pdf = _protector.Unprotect(resume.UserId, PURPOSE_PDF, encrypted);
        return new ResumeFile(new MemoryStream(pdf, writable: false), FileNameOf(resume));
    }

    public async Task DeleteAsync(CancellationToken cancellationToken = default)
    {
        var resume = await FindAsync();
        await _repository.DeleteAsync(resume);
        await _storage.DeleteAsync(resume.StorageKey, cancellationToken);

        _logger.LogInformation("Resume {ResumeId} deleted for user {UserId}.", resume.ResumeId, resume.UserId);
    }

    private async Task<UserResume> FindAsync() =>
        await _repository.GetAsync() ?? throw new NotFoundException(NOT_FOUND);

    /// <summary>Reads the upload into memory, checking the size before and after (the declared length can lie).</summary>
    private async Task<byte[]> ReadPdfAsync(Stream? content, long length, CancellationToken cancellationToken)
    {
        var max = _settings.MaxSizeBytes;
        if (content is null || length <= 0)
            throw new BadRequestException(FILE_REQUIRED);
        if (length > max)
            throw new PayloadTooLargeException(TooLarge(max));

        using var buffer = new MemoryStream();
        await content.CopyToAsync(buffer, cancellationToken);
        if (buffer.Length > max)
            throw new PayloadTooLargeException(TooLarge(max));
        if (buffer.Length == 0)
            throw new BadRequestException(FILE_REQUIRED);

        var bytes = buffer.ToArray();

        // Check the content, not the name/content type the client claims.
        if (!IsPdf(bytes))
            throw new UnsupportedMediaTypeException(ONLY_PDF);
        return bytes;
    }

    private async Task<string> ExtractTextAsync(byte[] bytes, CancellationToken cancellationToken)
    {
        string extracted;
        try
        {
            extracted = await _text.ExtractTextAsync(new MemoryStream(bytes, writable: false), cancellationToken);
        }
        catch (Exception ex) when (ex is not AppException and not OperationCanceledException)
        {
            _logger.LogWarning("Could not read the PDF uploaded by user {UserId} ({ErrorType}).",
                _currentUser.UserId, ex.GetType().Name);
            throw new UnprocessableException(UNREADABLE_PDF);
        }

        extracted = extracted.Trim();
        if (extracted.Length == 0)
            throw new UnprocessableException(NO_TEXT);
        if (extracted.Length > UserResume.EXTRACTED_TEXT_MAX_CHARACTERS)
            throw new UnprocessableException(TOO_MUCH_TEXT);
        return extracted;
    }

    private ResumeInfo ToInfo(UserResume resume) => new()
    {
        ResumeId = resume.ResumeId,
        FileName = FileNameOf(resume),
        SizeBytes = resume.SizeBytes,
        Markdown = _protector.Unprotect(resume.UserId, PURPOSE_MARKDOWN, resume.EncryptedMarkdown),
        MarkdownGeneratedByAi = resume.MarkdownGeneratedByAi,
        MarkdownEditedByUser = resume.MarkdownEditedByUser,
        UploadedAt = resume.UploadedAt,
        UpdatedAt = resume.UpdatedAt
    };

    private string FileNameOf(UserResume resume) =>
        _protector.Unprotect(resume.UserId, PURPOSE_FILE_NAME, resume.EncryptedFileName);

    private static string TooLarge(long max) => $"The PDF must be at most {max / (1024 * 1024.0):0.#} MB.";

    /// <summary>The Markdown column holds up to <see cref="UserResume.MARKDOWN_MAX_CHARACTERS"/>; the AI or the raw text could exceed it.</summary>
    internal static string Limit(string markdown)
    {
        markdown = markdown.Trim();
        return markdown.Length > UserResume.MARKDOWN_MAX_CHARACTERS ? markdown[..UserResume.MARKDOWN_MAX_CHARACTERS] : markdown;
    }

    internal static bool IsPdf(byte[] bytes)
    {
        // "%PDF-" must appear in the first 1 KB (the spec allows some leading bytes).
        var head = Encoding.ASCII.GetString(bytes, 0, Math.Min(bytes.Length, 1024));
        return head.Contains("%PDF-", StringComparison.Ordinal);
    }

    internal static string SafeFileName(string? name)
    {
        // Windows-style paths are not split by Path.GetFileName on Linux.
        var fileName = Path.GetFileName((name ?? string.Empty).Replace('\\', '/'));
        fileName = new string(fileName.Where(c => !char.IsControl(c) && c is not ('"' or '/')).ToArray()).Trim();
        if (fileName.Length > UserResume.FILE_NAME_MAX_CHARACTERS)
            fileName = fileName[^UserResume.FILE_NAME_MAX_CHARACTERS..];
        return string.IsNullOrWhiteSpace(fileName) ? "resume.pdf" : fileName;
    }
}
