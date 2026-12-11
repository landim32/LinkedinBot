using LinkedinBot.Domain.Saas.Models;
using LinkedinBot.Domain.Saas.Services;
using LinkedinBot.DTO.Models;

namespace LinkedinBot.Tests.Domain.Services;

public class CloudJobRoutingServiceTest
{
    private readonly CloudJobRoutingService _sut = new();
    private readonly CompatibilityResult _compatibility = new() { IsCompatible = true, ConfidenceScore = 0.9, Reasoning = "Good match." };

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void Decide_ShouldDismissAsIncompatible_WhenTheAnalyzerSaysNo(bool isEasyApply)
    {
        // Arrange
        var job = new JobListing { IsEasyApply = isEasyApply };
        _compatibility.Reasoning = "Missing Kotlin.";

        // Act
        var decision = _sut.Decide(job, shouldApply: false, _compatibility);

        // Assert
        Assert.Equal(CloudJobAction.Dismiss, decision.Action);
        Assert.Equal(ApplicationStatus.Incompatible, decision.Status);
        Assert.Equal("Missing Kotlin.", decision.Reason);
    }

    [Fact]
    public void Decide_ShouldApply_WhenCompatibleAndEasyApply()
    {
        // Act
        var decision = _sut.Decide(new JobListing { IsEasyApply = true }, shouldApply: true, _compatibility);

        // Assert
        Assert.Equal(CloudJobAction.Apply, decision.Action);
        Assert.Null(decision.Status);
        Assert.Null(decision.Reason);
    }

    [Fact]
    public void Decide_ShouldSkipWithAFixedReason_WhenCompatibleButExternal()
    {
        // Act
        var decision = _sut.Decide(new JobListing { IsEasyApply = false }, shouldApply: true, _compatibility);

        // Assert: the cloud never sends external applications
        Assert.Equal(CloudJobAction.Skip, decision.Action);
        Assert.Equal(ApplicationStatus.Skipped, decision.Status);
        Assert.Equal(UserJob.REASON_NOT_EASY_APPLY, decision.Reason);
    }
}
