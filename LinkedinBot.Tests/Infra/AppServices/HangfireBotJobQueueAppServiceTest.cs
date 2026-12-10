using Hangfire;
using Hangfire.Common;
using Hangfire.States;
using LinkedinBot.Infra.Saas.AppServices;
using LinkedinBot.Infra.Saas.Jobs;
using Moq;

namespace LinkedinBot.Tests.Infra.AppServices;

public class HangfireBotJobQueueAppServiceTest
{
    [Fact]
    public void Enqueue_ShouldQueueABotRunJobCarryingTheRunAndItsUser()
    {
        // Arrange
        Job? job = null;
        var client = new Mock<IBackgroundJobClient>();
        client.Setup(c => c.Create(It.IsAny<Job>(), It.IsAny<IState>()))
            .Callback<Job, IState>((j, _) => job = j)
            .Returns("job-1");
        var sut = new HangfireBotJobQueueAppService(client.Object);

        // Act
        var jobId = sut.Enqueue(botRunId: 7, userId: 5);

        // Assert
        Assert.Equal("job-1", jobId);
        Assert.NotNull(job);
        Assert.Equal(typeof(BotRunJob), job.Type);
        Assert.Equal(nameof(BotRunJob.RunAsync), job.Method.Name);
        Assert.Equal(7L, job.Args[0]);
        Assert.Equal(5L, job.Args[1]);
        Assert.Null(job.Args[2]);
    }
}
