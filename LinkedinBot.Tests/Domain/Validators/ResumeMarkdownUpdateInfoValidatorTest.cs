using LinkedinBot.Domain.Saas.Models;
using LinkedinBot.Domain.Saas.Validators;
using LinkedinBot.DTO.Resumes;
using AppValidationException = LinkedinBot.DTO.Exceptions.ValidationException;

namespace LinkedinBot.Tests.Domain.Validators;

public class ResumeMarkdownUpdateInfoValidatorTest
{
    private readonly ResumeMarkdownUpdateInfoValidator _sut = new();

    [Fact]
    public void Validate_ShouldAccept_MarkdownAtTheLimit_IgnoringSurroundingSpaces()
    {
        // Arrange
        var info = new ResumeMarkdownUpdateInfo { Markdown = "  " + new string('m', UserResume.MARKDOWN_MAX_CHARACTERS) + "\n" };

        // Act
        var result = _sut.Validate(info);

        // Assert
        Assert.True(result.IsValid);
    }

    [Theory]
    [InlineData("")]
    [InlineData("   \n ")]
    [InlineData(null)]
    public void Validate_ShouldReject_EmptyMarkdown(string? markdown)
    {
        // Act
        var result = _sut.Validate(new ResumeMarkdownUpdateInfo { Markdown = markdown! });

        // Assert
        var error = Assert.Single(result.Errors);
        Assert.Equal(nameof(ResumeMarkdownUpdateInfo.Markdown), error.PropertyName);
        Assert.Equal("Markdown is required.", error.ErrorMessage);
    }

    [Fact]
    public void Validate_ShouldReject_MarkdownOverTheLimit()
    {
        // Act
        var result = _sut.Validate(new ResumeMarkdownUpdateInfo { Markdown = new string('m', UserResume.MARKDOWN_MAX_CHARACTERS + 1) });

        // Assert
        Assert.Contains("at most", Assert.Single(result.Errors).ErrorMessage);
    }

    [Fact]
    public async Task ValidateOrThrowAsync_ShouldThrowWithCamelCaseField()
    {
        // Act
        var exception = await Assert.ThrowsAsync<AppValidationException>(
            () => _sut.ValidateOrThrowAsync(new ResumeMarkdownUpdateInfo()));

        // Assert
        Assert.True(exception.Errors.ContainsKey("markdown"));
    }
}
