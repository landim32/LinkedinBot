using Hangfire;
using LinkedinBot.CloudWorker.Extensions;
using LinkedinBot.DTO.Models;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;

namespace LinkedinBot.Tests.CloudWorker.Extensions;

public class CloudWorkerSetupTest
{
    [Fact]
    public void ConfigureServer_ShouldUseTheBotQueueSettings()
    {
        // Arrange
        var options = new BackgroundJobServerOptions();
        var settings = new BotQueueSettings { WorkerCount = 3, RetryDelaysSeconds = [5, 60] };

        // Act
        CloudWorkerSetup.ConfigureServer(options, settings);

        // Assert
        Assert.Equal(3, options.WorkerCount);
        Assert.Equal([BotQueueSettings.BOT_RUN_QUEUE, BotQueueSettings.DEFAULT_QUEUE], options.Queues);
        Assert.Equal(TimeSpan.FromSeconds(5), options.SchedulePollingInterval);
    }

    [Fact]
    public void ConfigureServer_ShouldCapTheSchedulePollingInterval()
    {
        // Arrange
        var options = new BackgroundJobServerOptions();

        // Act
        CloudWorkerSetup.ConfigureServer(options, new BotQueueSettings());

        // Assert
        Assert.Equal(CloudWorkerSetup.MAX_SCHEDULE_POLLING_INTERVAL, options.SchedulePollingInterval);
    }

    [Fact]
    public void AddCloudWorkerServer_ShouldOnlyAddTheHangfireServer()
    {
        // Arrange
        var services = new ServiceCollection();

        // Act
        services.AddCloudWorkerServer();

        // Assert
        Assert.Contains(services, d => d.ServiceType == typeof(IHostedService));
    }
}
