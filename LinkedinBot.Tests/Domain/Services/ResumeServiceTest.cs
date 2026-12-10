using System.Text;
using LinkedinBot.Domain.Saas.Models;
using LinkedinBot.Domain.Saas.Repositories.Interfaces;
using LinkedinBot.Domain.Saas.Services;
using LinkedinBot.Domain.Saas.Validators;
using LinkedinBot.DTO.Exceptions;
using LinkedinBot.DTO.Models;
using LinkedinBot.DTO.Resumes;
using LinkedinBot.Infra.Interfaces.AppServices;
using LinkedinBot.Infra.Saas.AppServices;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using Moq;
using AppValidationException = LinkedinBot.DTO.Exceptions.ValidationException;

namespace LinkedinBot.Tests.Domain.Services;

public class ResumeServiceTest
{
    private const long USER_ID = 5;
    private static readonly byte[] PDF = Encoding.ASCII.GetBytes("%PDF-1.7\nfake resume");

    private readonly Mock<IResumeRepository> _repository = new();
    private readonly Mock<IResumeTextAppService> _text = new();
    private readonly Mock<IFileStorageAppService> _storage = new();
    private readonly UserDataProtector _protector = new(new EphemeralDataProtectionProvider());
    private readonly CurrentUserContext _currentUser = new();
    private readonly Dictionary<string, byte[]> _files = new();
    private readonly ResumeService _sut;

    public ResumeServiceTest()
    {
        _currentUser.SetUser(USER_ID);
        _text.Setup(t => t.ExtractTextAsync(It.IsAny<Stream>(), It.IsAny<CancellationToken>())).ReturnsAsync(" Maria Silva \n.NET ");
        _text.Setup(t => t.ConvertToMarkdownAsync(It.IsAny<string>(), It.IsAny<CancellationToken>())).ReturnsAsync("# Maria Silva");

        _storage.Setup(s => s.SaveAsync(It.IsAny<string>(), It.IsAny<Stream>(), It.IsAny<CancellationToken>()))
            .Returns<string, Stream, CancellationToken>(async (key, stream, _) =>
            {
                using var buffer = new MemoryStream();
                await stream.CopyToAsync(buffer);
                _files[key] = buffer.ToArray();
            });
        _storage.Setup(s => s.OpenReadAsync(It.IsAny<string>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync((string key, CancellationToken _) => _files.TryGetValue(key, out var b) ? new MemoryStream(b) : null);
        _storage.Setup(s => s.DeleteAsync(It.IsAny<string>(), It.IsAny<CancellationToken>()))
            .Callback<string, CancellationToken>((key, _) => _files.Remove(key))
            .Returns(Task.CompletedTask);

        _sut = new ResumeService(
            _repository.Object, _text.Object, _storage.Object, _protector, _currentUser,
            new ResumeMarkdownUpdateInfoValidator(),
            Options.Create(new ResumeUploadSettings { MaxSizeBytes = 1024 }),
            NullLogger<ResumeService>.Instance);
    }

    private UserResume Existing(string markdown = "# Old", string key = "users/5/resume/old.pdf")
    {
        _files[key] = _protector.Protect(USER_ID, ResumeService.PURPOSE_PDF, PDF);
        return new UserResume
        {
            ResumeId = 9,
            UserId = USER_ID,
            EncryptedFileName = _protector.Protect(USER_ID, ResumeService.PURPOSE_FILE_NAME, "old.pdf"),
            StorageKey = key,
            SizeBytes = PDF.Length,
            EncryptedExtractedText = _protector.Protect(USER_ID, ResumeService.PURPOSE_EXTRACTED_TEXT, "Old text"),
            EncryptedMarkdown = _protector.Protect(USER_ID, ResumeService.PURPOSE_MARKDOWN, markdown),
            MarkdownEditedByUser = true,
            UploadedAt = new DateTime(2026, 1, 1, 0, 0, 0, DateTimeKind.Utc),
            UpdatedAt = new DateTime(2026, 1, 1, 0, 0, 0, DateTimeKind.Utc)
        };
    }

    private Task<ResumeUploadResult> Upload(byte[]? bytes = null, string? fileName = "cv.pdf") =>
        _sut.UploadAsync(new MemoryStream(bytes ?? PDF), (bytes ?? PDF).Length, fileName);

    [Fact]
    public async Task UploadAsync_ShouldStoreEverythingEncrypted_AndReturnThePlainMarkdown()
    {
        // Arrange
        UserResume? inserted = null;
        _repository.Setup(r => r.InsertAsync(It.IsAny<UserResume>()))
            .Callback<UserResume>(r => { r.ResumeId = 3; inserted = r; })
            .Returns(Task.CompletedTask);

        // Act
        var result = await Upload(fileName: @"C:\Users\maria\Maria CV.pdf");

        // Assert
        Assert.True(result.Created);
        Assert.Equal(3, result.Resume.ResumeId);
        Assert.Equal("# Maria Silva", result.Resume.Markdown);
        Assert.Equal("Maria CV.pdf", result.Resume.FileName);
        Assert.True(result.Resume.MarkdownGeneratedByAi);
        Assert.False(result.Resume.MarkdownEditedByUser);
        Assert.Equal(PDF.Length, result.Resume.SizeBytes);

        Assert.NotNull(inserted);
        Assert.StartsWith($"users/{USER_ID}/resume/", inserted!.StorageKey);
        Assert.DoesNotContain("Maria", inserted.EncryptedMarkdown);
        Assert.DoesNotContain("Maria", inserted.EncryptedFileName);
        Assert.DoesNotContain("Maria", inserted.EncryptedExtractedText);
        Assert.Equal("Maria Silva \n.NET", _protector.Unprotect(USER_ID, ResumeService.PURPOSE_EXTRACTED_TEXT, inserted.EncryptedExtractedText));

        var stored = Assert.Single(_files);
        Assert.NotEqual(PDF, stored.Value);
        Assert.Equal(PDF, _protector.Unprotect(USER_ID, ResumeService.PURPOSE_PDF, stored.Value));
    }

    [Fact]
    public async Task UploadAsync_ShouldReplaceTheExistingResume_AndRemoveTheOldFile()
    {
        // Arrange
        var existing = Existing();
        _repository.Setup(r => r.GetAsync()).ReturnsAsync(existing);

        // Act
        var result = await Upload();

        // Assert
        Assert.False(result.Created);
        Assert.Equal(9, result.Resume.ResumeId);
        Assert.False(result.Resume.MarkdownEditedByUser);
        _repository.Verify(r => r.UpdateAsync(existing), Times.Once);
        Assert.DoesNotContain("users/5/resume/old.pdf", _files.Keys);
        Assert.Single(_files);
    }

    [Fact]
    public async Task UploadAsync_ShouldKeepTheExtractedText_WhenTheAiFails()
    {
        // Arrange
        _text.Setup(t => t.ConvertToMarkdownAsync(It.IsAny<string>(), It.IsAny<CancellationToken>()))
            .ThrowsAsync(new HttpRequestException("down"));

        // Act
        var result = await Upload();

        // Assert
        Assert.Equal("Maria Silva \n.NET", result.Resume.Markdown);
        Assert.False(result.Resume.MarkdownGeneratedByAi);
    }

    [Fact]
    public async Task UploadAsync_ShouldCutTheAiMarkdownToTheColumnLimit()
    {
        // Arrange
        _text.Setup(t => t.ConvertToMarkdownAsync(It.IsAny<string>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(new string('m', UserResume.MARKDOWN_MAX_CHARACTERS + 10));

        // Act
        var result = await Upload();

        // Assert
        Assert.Equal(UserResume.MARKDOWN_MAX_CHARACTERS, result.Resume.Markdown.Length);
    }

    [Fact]
    public async Task UploadAsync_ShouldRemoveTheNewFile_WhenSavingFails()
    {
        // Arrange
        _repository.Setup(r => r.InsertAsync(It.IsAny<UserResume>())).ThrowsAsync(new ConflictException("concurrent"));

        // Act
        await Assert.ThrowsAsync<ConflictException>(() => Upload());

        // Assert
        Assert.Empty(_files);
    }

    [Fact]
    public async Task UploadAsync_ShouldRequireAFile()
    {
        await Assert.ThrowsAsync<BadRequestException>(() => _sut.UploadAsync(null, 0, null));
        await Assert.ThrowsAsync<BadRequestException>(() => _sut.UploadAsync(new MemoryStream(), 0, "cv.pdf"));
    }

    [Fact]
    public async Task UploadAsync_ShouldReject_FilesOverTheLimit_EvenWhenTheDeclaredLengthLies()
    {
        // Arrange
        var big = Encoding.ASCII.GetBytes("%PDF-" + new string('x', 2000));

        // Act + Assert
        await Assert.ThrowsAsync<PayloadTooLargeException>(() => _sut.UploadAsync(new MemoryStream(big), big.Length, "cv.pdf"));
        await Assert.ThrowsAsync<PayloadTooLargeException>(() => _sut.UploadAsync(new MemoryStream(big), 10, "cv.pdf"));
    }

    [Fact]
    public async Task UploadAsync_ShouldReject_ContentThatIsNotAPdf()
    {
        await Assert.ThrowsAsync<UnsupportedMediaTypeException>(() => Upload(Encoding.ASCII.GetBytes("PK\u0003\u0004 docx")));
    }

    [Fact]
    public async Task UploadAsync_ShouldAnswer422_WhenThePdfCannotBeRead()
    {
        // Arrange
        _text.Setup(t => t.ExtractTextAsync(It.IsAny<Stream>(), It.IsAny<CancellationToken>()))
            .ThrowsAsync(new InvalidOperationException("broken xref"));

        // Act
        var exception = await Assert.ThrowsAsync<UnprocessableException>(() => Upload());

        // Assert
        Assert.Equal(ResumeService.UNREADABLE_PDF, exception.Message);
    }

    [Fact]
    public async Task UploadAsync_ShouldKeepTheMessageOfBusinessErrorsFromTheExtraction()
    {
        // Arrange
        _text.Setup(t => t.ExtractTextAsync(It.IsAny<Stream>(), It.IsAny<CancellationToken>()))
            .ThrowsAsync(new UnprocessableException("The PDF must have at most 20 pages."));

        // Act
        var exception = await Assert.ThrowsAsync<UnprocessableException>(() => Upload());

        // Assert
        Assert.Contains("20 pages", exception.Message);
    }

    [Fact]
    public async Task UploadAsync_ShouldAnswer422_WhenThePdfHasNoText()
    {
        // Arrange
        _text.Setup(t => t.ExtractTextAsync(It.IsAny<Stream>(), It.IsAny<CancellationToken>())).ReturnsAsync("  ");

        // Act
        var exception = await Assert.ThrowsAsync<UnprocessableException>(() => Upload());

        // Assert
        Assert.Equal(ResumeService.NO_TEXT, exception.Message);
        Assert.Empty(_files);
    }

    [Fact]
    public async Task UploadAsync_ShouldRequireACurrentUser()
    {
        // Arrange
        var sut = new ResumeService(
            _repository.Object, _text.Object, _storage.Object, _protector, new CurrentUserContext(),
            new ResumeMarkdownUpdateInfoValidator(), Options.Create(new ResumeUploadSettings()),
            NullLogger<ResumeService>.Instance);

        // Act + Assert
        await Assert.ThrowsAsync<UnauthorizedException>(() => sut.UploadAsync(new MemoryStream(PDF), PDF.Length, "cv.pdf"));
    }

    [Fact]
    public async Task GetAsync_ShouldThrowNotFound_WhenThereIsNoResume()
    {
        await Assert.ThrowsAsync<NotFoundException>(() => _sut.GetAsync());
    }

    [Fact]
    public async Task UpdateMarkdownAsync_ShouldSaveTheTrimmedMarkdownEncrypted()
    {
        // Arrange
        var existing = Existing();
        _repository.Setup(r => r.GetAsync()).ReturnsAsync(existing);

        // Act
        var result = await _sut.UpdateMarkdownAsync(new ResumeMarkdownUpdateInfo { Markdown = "  # Edited \n" });

        // Assert
        Assert.Equal("# Edited", result.Markdown);
        Assert.True(result.MarkdownEditedByUser);
        Assert.Equal("# Edited", _protector.Unprotect(USER_ID, ResumeService.PURPOSE_MARKDOWN, existing.EncryptedMarkdown));
        _repository.Verify(r => r.UpdateAsync(existing), Times.Once);
    }

    [Fact]
    public async Task UpdateMarkdownAsync_ShouldValidateBeforeLookingForTheResume()
    {
        // Act
        await Assert.ThrowsAsync<AppValidationException>(() => _sut.UpdateMarkdownAsync(new ResumeMarkdownUpdateInfo()));

        // Assert
        _repository.Verify(r => r.GetAsync(), Times.Never);
    }

    [Fact]
    public async Task RegenerateMarkdownAsync_ShouldConvertTheStoredTextAgain_DiscardingEdits()
    {
        // Arrange
        var existing = Existing();
        _repository.Setup(r => r.GetAsync()).ReturnsAsync(existing);

        // Act
        var result = await _sut.RegenerateMarkdownAsync();

        // Assert
        Assert.Equal("# Maria Silva", result.Markdown);
        Assert.True(result.MarkdownGeneratedByAi);
        Assert.False(result.MarkdownEditedByUser);
        _text.Verify(t => t.ConvertToMarkdownAsync("Old text", It.IsAny<CancellationToken>()), Times.Once);
    }

    [Fact]
    public async Task RegenerateMarkdownAsync_ShouldAnswer503_WhenTheAiFails_KeepingTheResume()
    {
        // Arrange
        var existing = Existing();
        _repository.Setup(r => r.GetAsync()).ReturnsAsync(existing);
        _text.Setup(t => t.ConvertToMarkdownAsync(It.IsAny<string>(), It.IsAny<CancellationToken>()))
            .ThrowsAsync(new HttpRequestException("down"));

        // Act
        var exception = await Assert.ThrowsAsync<ServiceUnavailableException>(() => _sut.RegenerateMarkdownAsync());

        // Assert
        Assert.Equal(ResumeService.AI_UNAVAILABLE, exception.Message);
        Assert.Null(exception.InnerException);
        _repository.Verify(r => r.UpdateAsync(It.IsAny<UserResume>()), Times.Never);
    }

    [Fact]
    public async Task OpenFileAsync_ShouldReturnTheDecryptedPdf()
    {
        // Arrange
        _repository.Setup(r => r.GetAsync()).ReturnsAsync(Existing());

        // Act
        var file = await _sut.OpenFileAsync();
        using var buffer = new MemoryStream();
        await file.Content.CopyToAsync(buffer);

        // Assert
        Assert.Equal("old.pdf", file.FileName);
        Assert.Equal(PDF, buffer.ToArray());
    }

    [Fact]
    public async Task OpenFileAsync_ShouldThrowNotFound_WhenTheFileIsMissing()
    {
        // Arrange
        var existing = Existing();
        _files.Clear();
        _repository.Setup(r => r.GetAsync()).ReturnsAsync(existing);

        // Act + Assert
        await Assert.ThrowsAsync<NotFoundException>(() => _sut.OpenFileAsync());
    }

    [Fact]
    public async Task DeleteAsync_ShouldRemoveTheRowAndTheFile()
    {
        // Arrange
        var existing = Existing();
        _repository.Setup(r => r.GetAsync()).ReturnsAsync(existing);

        // Act
        await _sut.DeleteAsync();

        // Assert
        _repository.Verify(r => r.DeleteAsync(existing), Times.Once);
        Assert.Empty(_files);
    }

    [Theory]
    [InlineData("%PDF-1.7", true)]
    [InlineData("\r\n  %PDF-1.4", true)]
    [InlineData("PK", false)]
    [InlineData("", false)]
    public void IsPdf_ShouldCheckTheMagicBytes(string head, bool expected)
    {
        Assert.Equal(expected, ResumeService.IsPdf(Encoding.ASCII.GetBytes(head)));
    }

    [Theory]
    [InlineData("cv.pdf", "cv.pdf")]
    [InlineData("../../etc/passwd", "passwd")]
    [InlineData(@"C:\docs\cv.pdf", "cv.pdf")]
    [InlineData("a\"b\u0001.pdf", "ab.pdf")]
    [InlineData(null, "resume.pdf")]
    [InlineData("   ", "resume.pdf")]
    public void SafeFileName_ShouldKeepOnlyASafeName(string? name, string expected)
    {
        Assert.Equal(expected, ResumeService.SafeFileName(name));
    }

    [Fact]
    public void SafeFileName_ShouldLimitTheLength()
    {
        Assert.Equal(UserResume.FILE_NAME_MAX_CHARACTERS, ResumeService.SafeFileName(new string('a', 400) + ".pdf").Length);
    }
}
