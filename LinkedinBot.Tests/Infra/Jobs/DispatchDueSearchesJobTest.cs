using System.Reflection;
using Hangfire;
using LinkedinBot.Domain.Saas.Services.Interfaces;
using LinkedinBot.Infra.Saas.Jobs;
using Moq;

namespace LinkedinBot.Tests.Infra.Jobs;

public class DispatchDueSearchesJobTest
{
    [Fact]
    public async Task RunAsync_ShouldDispatchTheDueSearches()
    {
        // Arrange
        var dispatch = new Mock<IBotDispatchService>();
        var sut = new DispatchDueSearchesJob(dispatch.Object);

        // Act
        await sut.RunAsync(CancellationToken.None);

        // Assert
        dispatch.Verify(d => d.DispatchDueAsync(CancellationToken.None), Times.Once);
    }

    [Fact]
    public void RunAsync_ShouldNeverRunConcurrently_NorBeRetried()
    {
        // Arrange
        var method = typeof(DispatchDueSearchesJob).GetMethod(nameof(DispatchDueSearchesJob.RunAsync))!;

        // Act
        var retry = method.GetCustomAttribute<AutomaticRetryAttribute>();
        var concurrency = method.GetCustomAttribute<DisableConcurrentExecutionAttribute>();

        // Assert
        Assert.NotNull(concurrency);
        Assert.Equal(0, retry!.Attempts);
        Assert.Equal(AttemptsExceededAction.Delete, retry.OnAttemptsExceeded);
    }
}
