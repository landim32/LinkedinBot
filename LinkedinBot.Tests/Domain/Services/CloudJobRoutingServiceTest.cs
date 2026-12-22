using LinkedinBot.Domain.Saas.Models;
using LinkedinBot.Domain.Saas.Services;
using LinkedinBot.DTO.Models;

namespace LinkedinBot.Tests.Domain.Services;

public class CloudJobRoutingServiceTest
{
    private readonly CloudJobRoutingService _sut = new();

    private static UserJob Analyzed(bool shouldApply, string reasoning = "Good match.") =>
        new() { Status = JobStatus.Analyzed, ShouldApply = shouldApply, ConfidenceScore = 0.9, AiMessage = reasoning };

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void Decide_ShouldDismissAsIncompatible_WithTheAiReasoning_WhenTheAnalyzerSaysNo(bool isEasyApply)
    {
        // Act
        var decision = _sut.Decide(new JobListing { IsEasyApply = isEasyApply }, Analyzed(false, "Missing Kotlin."));

        // Assert
        Assert.Equal(CloudJobAction.Dismiss, decision.Action);
        Assert.Equal(JobStatus.Incompatible, decision.Status);
        Assert.Equal("Missing Kotlin.", decision.Reason);
    }

    [Fact]
    public void Decide_ShouldAutoApply_WhenCompatibleAndEasyApply()
    {
        // Act
        var decision = _sut.Decide(new JobListing { IsEasyApply = true }, Analyzed(true));

        // Assert
        Assert.Equal(CloudJobAction.Apply, decision.Action);
        Assert.Equal(JobStatus.AutoApply, decision.Status);
        Assert.Equal(UserJob.REASON_AUTO_APPLY, decision.Reason);
        Assert.Null(decision.PendingReasonCode);
    }

    [Fact]
    public void Decide_ShouldLeaveItToTheUser_WhenCompatibleButExternal()
    {
        // Act
        var decision = _sut.Decide(new JobListing { IsEasyApply = false }, Analyzed(true));

        // Assert: the cloud never sends external applications
        Assert.Equal(CloudJobAction.Skip, decision.Action);
        Assert.Equal(JobStatus.ManualPending, decision.Status);
        Assert.Equal(UserJob.REASON_NOT_EASY_APPLY, decision.Reason);
        Assert.Equal(PendingReasonCode.ExternalApplication, decision.PendingReasonCode);
    }
}
