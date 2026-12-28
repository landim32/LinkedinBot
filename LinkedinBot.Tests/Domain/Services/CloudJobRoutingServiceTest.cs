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
        var decision = _sut.Decide(new JobListing { Kind = isEasyApply ? ApplyKind.EasyApply : ApplyKind.External }, Analyzed(false, "Missing Kotlin."));

        // Assert
        Assert.Equal(CloudJobAction.Dismiss, decision.Action);
        Assert.Equal(JobStatus.Incompatible, decision.Status);
        Assert.Equal("Missing Kotlin.", decision.Reason);
    }

    [Fact]
    public void Decide_ShouldAutoApply_WhenCompatibleAndEasyApply()
    {
        // Act
        var decision = _sut.Decide(new JobListing { Kind = ApplyKind.EasyApply }, Analyzed(true));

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
        var decision = _sut.Decide(new JobListing { Kind = ApplyKind.External }, Analyzed(true));

        // Assert: the cloud never sends external applications
        Assert.Equal(CloudJobAction.Skip, decision.Action);
        Assert.Equal(JobStatus.ManualPending, decision.Status);
        Assert.Equal(UserJob.REASON_NOT_EASY_APPLY, decision.Reason);
        Assert.Equal(PendingReasonCode.ExternalApplication, decision.PendingReasonCode);
    }

    [Theory]
    [InlineData(ApplyKind.EasyApply, JobStatus.Analyzed, CloudJobAction.Apply)]
    [InlineData(ApplyKind.External, JobStatus.Analyzed, CloudJobAction.Skip)]
    [InlineData(ApplyKind.None, JobStatus.Analyzed, CloudJobAction.Retry)]
    [InlineData(ApplyKind.EasyApply, JobStatus.AutoApply, CloudJobAction.Apply)]
    [InlineData(ApplyKind.External, JobStatus.AutoApply, CloudJobAction.Skip)]
    [InlineData(ApplyKind.None, JobStatus.AutoApply, CloudJobAction.Retry)]
    public void Decide_ShouldFollowTheApplyKind_ForCompatibleJobs(ApplyKind kind, JobStatus status, CloudJobAction expected)
    {
        var job = Analyzed(true);
        job.Status = status;

        var decision = _sut.Decide(new JobListing { Kind = kind }, job);

        Assert.Equal(expected, decision.Action);
    }

    [Theory]
    [InlineData(ApplyKind.EasyApply)]
    [InlineData(ApplyKind.External)]
    [InlineData(ApplyKind.None)]
    public void Decide_ShouldDismissAnIncompatibleJob_OfAnyKind(ApplyKind kind) =>
        Assert.Equal(CloudJobAction.Dismiss, _sut.Decide(new JobListing { Kind = kind }, Analyzed(false)).Action);

    [Theory]
    [InlineData(ApplyKind.External, false, true)]
    [InlineData(ApplyKind.External, true, true)]
    [InlineData(ApplyKind.None, true, true)]
    [InlineData(ApplyKind.None, false, false)]
    [InlineData(ApplyKind.EasyApply, false, false)]
    [InlineData(ApplyKind.EasyApply, true, false)]
    public void BelongsToExternalPass_ShouldTakeExternalJobs_AndKnownUnknownOnes(ApplyKind kind, bool tracked, bool expected) =>
        Assert.Equal(expected, _sut.BelongsToExternalPass(new JobListing { Kind = kind }, tracked ? new UserJob() : null));
}
