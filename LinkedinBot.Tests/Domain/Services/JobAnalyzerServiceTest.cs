using LinkedinBot.Domain.Services;
using LinkedinBot.Domain.Services.Interfaces;
using LinkedinBot.DTO.Models;
using Microsoft.Extensions.Logging.Abstractions;
using Moq;

namespace LinkedinBot.Tests.Domain.Services;

public class JobAnalyzerServiceTest
{
    private readonly Mock<IChatGptService> _ai = new();
    private readonly JobAnalyzerService _sut;
    private readonly JobListing _job = new() { Title = "Dev", Company = "ACME" };

    public JobAnalyzerServiceTest() => _sut = new JobAnalyzerService(_ai.Object, NullLogger<JobAnalyzerService>.Instance);

    private void AiReturns(bool compatible, double score) =>
        _ai.Setup(a => a.AnalyzeJobCompatibilityAsync(_job)).ReturnsAsync(new CompatibilityResult { IsCompatible = compatible, ConfidenceScore = score });

    [Theory]
    [InlineData(0.59, false)]
    [InlineData(0.6, true)]
    public async Task EvaluateJobAsync_ShouldKeepTheLocalBotsThreshold(double score, bool expected)
    {
        // Arrange
        AiReturns(true, score);

        // Act
        var (shouldApply, _) = await _sut.EvaluateJobAsync(_job);

        // Assert
        Assert.Equal(expected, shouldApply);
    }

    [Theory]
    [InlineData(0.7, 0.8, false)]
    [InlineData(0.8, 0.8, true)]
    [InlineData(0.3, 0.2, true)]
    public async Task EvaluateJobAsync_ShouldUseTheGivenThreshold(double score, double threshold, bool expected)
    {
        // Arrange
        AiReturns(true, score);

        // Act
        var (shouldApply, _) = await _sut.EvaluateJobAsync(_job, threshold);

        // Assert
        Assert.Equal(expected, shouldApply);
    }

    [Fact]
    public async Task EvaluateJobAsync_ShouldNotApply_WhenTheAiSaysIncompatible_EvenAboveTheThreshold()
    {
        // Arrange
        AiReturns(false, 0.95);

        // Act
        var (shouldApply, result) = await _sut.EvaluateJobAsync(_job, 0.5);

        // Assert
        Assert.False(shouldApply);
        Assert.False(result.IsCompatible);
    }
}
