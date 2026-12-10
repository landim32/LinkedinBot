using LinkedinBot.DTO.Exceptions;
using LinkedinBot.DTO.Models;
using LinkedinBot.Infra.Saas.AppServices;
using LinkedinBot.Tests.Helpers;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;

namespace LinkedinBot.Tests.Infra.AppServices;

public class PdfResumeTextAppServiceTest
{
    private static PdfResumeTextAppService Create(int maxPages = 20) => new(
        Options.Create(new OpenAISettings()),
        Options.Create(new ResumeUploadSettings { MaxPages = maxPages }),
        NullLogger<PdfResumeTextAppService>.Instance);

    [Fact]
    public async Task ExtractTextAsync_ShouldReturnTheTextOfEveryPage()
    {
        // Arrange
        var pdf = TestPdf.WithText("Maria Silva", "Senior .NET Developer");

        // Act
        var text = await Create().ExtractTextAsync(new MemoryStream(pdf));

        // Assert
        Assert.Contains("Maria Silva", text);
        Assert.Contains("Senior .NET Developer", text);
    }

    [Fact]
    public async Task ExtractTextAsync_ShouldReturnEmpty_WhenThePdfHasNoTextLayer()
    {
        // Act
        var text = await Create().ExtractTextAsync(new MemoryStream(TestPdf.WithoutText()));

        // Assert
        Assert.Equal(string.Empty, text);
    }

    [Fact]
    public async Task ExtractTextAsync_ShouldReject_PdfsWithTooManyPages()
    {
        // Arrange
        var pdf = TestPdf.WithText("1", "2", "3");

        // Act + Assert
        var exception = await Assert.ThrowsAsync<UnprocessableException>(
            () => Create(maxPages: 2).ExtractTextAsync(new MemoryStream(pdf)));
        Assert.Contains("at most 2 pages", exception.Message);
    }

    [Fact]
    public async Task ConvertToMarkdownAsync_ShouldFail_WithoutApiKey()
    {
        await Assert.ThrowsAsync<InvalidOperationException>(() => Create().ConvertToMarkdownAsync("text"));
    }

    [Theory]
    [InlineData("```markdown\n# Maria\n```", "# Maria")]
    [InlineData("```markdown\r\n# Maria\r\n```", "# Maria")]
    [InlineData("```\n# Maria\n```", "# Maria")]
    [InlineData("  # Maria  ", "# Maria")]
    public void StripCodeFence_ShouldRemoveOnlyAFenceAroundTheWholeAnswer(string answer, string expected)
    {
        Assert.Equal(expected, PdfResumeTextAppService.StripCodeFence(answer));
    }

    [Fact]
    public void StripCodeFence_ShouldKeepLinesThatEndWithMarkdown()
    {
        // Arrange (a line of the resume ending in "markdown" was removed by the old implementation)
        const string answer = "```markdown\n# Maria\n- Writes docs in markdown\n- Skills: markdown\n```";

        // Act
        var markdown = PdfResumeTextAppService.StripCodeFence(answer);

        // Assert
        Assert.Equal("# Maria\n- Writes docs in markdown\n- Skills: markdown", markdown);
    }

    [Fact]
    public void StripCodeFence_ShouldKeepCodeBlocksInsideTheResume()
    {
        // Arrange
        const string answer = "# Maria\n```\ncode\n```\nEnd";

        // Act + Assert
        Assert.Equal(answer, PdfResumeTextAppService.StripCodeFence(answer));
    }
}
