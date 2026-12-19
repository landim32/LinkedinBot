using LinkedinBot.Domain.Saas.Models;

namespace LinkedinBot.Tests.Domain.Services;

public class JobStatusFlowTest
{
    [Theory]
    [InlineData(JobStatus.Found, JobStatus.Analyzed)]
    [InlineData(JobStatus.Found, JobStatus.Failed)]
    [InlineData(JobStatus.Analyzed, JobStatus.Incompatible)]
    [InlineData(JobStatus.Analyzed, JobStatus.AutoApply)]
    [InlineData(JobStatus.Analyzed, JobStatus.ManualPending)]
    [InlineData(JobStatus.Analyzed, JobStatus.Failed)]
    [InlineData(JobStatus.AutoApply, JobStatus.Applied)]
    [InlineData(JobStatus.AutoApply, JobStatus.ManualPending)]
    [InlineData(JobStatus.AutoApply, JobStatus.Failed)]
    [InlineData(JobStatus.ManualPending, JobStatus.Applied)]
    public void CanTransition_ShouldAllowTheFlow(JobStatus from, JobStatus to) =>
        Assert.True(JobStatusFlow.CanTransition(from, to));

    [Theory]
    [InlineData(JobStatus.Found, JobStatus.AutoApply)]
    [InlineData(JobStatus.Found, JobStatus.Applied)]
    [InlineData(JobStatus.Analyzed, JobStatus.Applied)]
    [InlineData(JobStatus.Analyzed, JobStatus.Found)]
    [InlineData(JobStatus.ManualPending, JobStatus.AutoApply)]
    [InlineData(JobStatus.Found, JobStatus.Found)]
    [InlineData((JobStatus)0, JobStatus.Found)]
    public void CanTransition_ShouldRejectSkipsAndGoingBack(JobStatus from, JobStatus to) =>
        Assert.False(JobStatusFlow.CanTransition(from, to));

    [Theory]
    [InlineData(JobStatus.Incompatible)]
    [InlineData(JobStatus.Applied)]
    [InlineData(JobStatus.Failed)]
    public void FinalStatuses_ShouldHaveNoWayOut(JobStatus status)
    {
        // Assert
        Assert.True(JobStatusFlow.IsFinal(status));
        Assert.All(Enum.GetValues<JobStatus>(), to => Assert.False(JobStatusFlow.CanTransition(status, to)));
    }

    [Theory]
    [InlineData(JobStatus.Found, true)]
    [InlineData(JobStatus.Analyzed, true)]
    [InlineData(JobStatus.AutoApply, true)]
    [InlineData(JobStatus.ManualPending, false)]
    [InlineData(JobStatus.Incompatible, false)]
    [InlineData(JobStatus.Applied, false)]
    [InlineData(JobStatus.Failed, false)]
    public void NeedsBot_ShouldBeTrueOnlyWhileTheBotHasWorkToDo(JobStatus status, bool expected) =>
        Assert.Equal(expected, JobStatusFlow.NeedsBot(status));

    [Fact]
    public void JobStatus_ShouldStartAtOne_TheColumnDefault() =>
        Assert.Equal(1, (int)JobStatus.Found);
}
