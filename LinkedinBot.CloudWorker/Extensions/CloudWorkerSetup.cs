using Hangfire;
using LinkedinBot.DTO.Models;
using Microsoft.Extensions.Options;

namespace LinkedinBot.CloudWorker.Extensions;

/// <summary>
/// Host-only wiring of the CloudWorker: the Hangfire server. Every service (jobs, queue client, storage, retry policy)
/// is registered by <c>SaasInitializer.RegisterCloudBot()</c> in Application; the settings come from
/// <see cref="BotQueueSettings"/> (IOptions), never from IConfiguration here.
/// </summary>
public static class CloudWorkerSetup
{
    /// <summary>Upper bound of how often scheduled retries are picked up.</summary>
    internal static readonly TimeSpan MAX_SCHEDULE_POLLING_INTERVAL = TimeSpan.FromSeconds(15);

    /// <summary>
    /// Hangfire server: BotQueue:WorkerCount parallel bot runs in this instance (each one will hold a browser: memory
    /// bound), on the "bot" and "default" queues. Scale horizontally with more instances.
    /// </summary>
    public static IServiceCollection AddCloudWorkerServer(this IServiceCollection services)
    {
        services.AddHangfireServer((provider, options) => ConfigureServer(options, provider.GetRequiredService<IOptions<BotQueueSettings>>().Value));
        return services;
    }

    internal static void ConfigureServer(BackgroundJobServerOptions options, BotQueueSettings settings)
    {
        options.WorkerCount = settings.WorkerCount;
        options.Queues = [BotQueueSettings.BOT_RUN_QUEUE, BotQueueSettings.DEFAULT_QUEUE];
        var shortestDelay = TimeSpan.FromSeconds(Math.Max(settings.RetryDelays().Min(), 1));
        options.SchedulePollingInterval = shortestDelay < MAX_SCHEDULE_POLLING_INTERVAL ? shortestDelay : MAX_SCHEDULE_POLLING_INTERVAL;
    }
}
