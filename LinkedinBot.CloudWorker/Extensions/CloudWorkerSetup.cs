using Hangfire;
using Hangfire.PostgreSql;
using LinkedinBot.CloudWorker.AppServices;
using LinkedinBot.CloudWorker.Jobs;
using LinkedinBot.DTO.Models;
using LinkedinBot.Infra.Interfaces.AppServices;

namespace LinkedinBot.CloudWorker.Extensions;

public static class CloudWorkerSetup
{
    /// <summary>
    /// Job user context, Hangfire job queue, retry/dead-letter policy and the Hangfire server.
    /// <paramref name="useStorage"/> picks the storage (Postgres in production, see <see cref="UsePostgres"/>).
    /// </summary>
    public static IServiceCollection AddCloudBotQueue(
        this IServiceCollection services, IConfiguration configuration, Action<IGlobalConfiguration> useStorage)
    {
        var queue = configuration.GetSection(BotQueueSettings.SectionName).Get<BotQueueSettings>() ?? new BotQueueSettings();
        if (queue.MaxAttempts < 1 || queue.WorkerCount < 1 || queue.RetryDelaysSeconds.Any(d => d < 0))
            throw new InvalidOperationException("BotQueue: MaxAttempts and WorkerCount must be >= 1 and RetryDelaysSeconds >= 0.");
        var retryDelays = Enumerable.Range(0, Math.Max(queue.MaxAttempts - 1, 1)).Select(queue.RetryDelaySeconds).ToArray();

        // Each job runs in its own DI scope; the job sets the user before touching tenant data.
        services.AddScoped<JobUserContext>();
        services.AddScoped<ICurrentUserAccessor>(sp => sp.GetRequiredService<JobUserContext>());
        services.AddSingleton<IBotJobQueueAppService, HangfireBotJobQueueAppService>();

        services.AddHangfire(config =>
        {
            config
                .SetDataCompatibilityLevel(CompatibilityLevel.Version_180)
                .UseSimpleAssemblyNameTypeSerializer()
                .UseRecommendedSerializerSettings()
                // Retries of bot runs; after the last one the job stays in "Failed" (dead-letter).
                .UseFilter(new AutomaticRetryAttribute
                {
                    Attempts = queue.MaxAttempts - 1,
                    DelaysInSeconds = retryDelays,
                    OnAttemptsExceeded = AttemptsExceededAction.Fail
                });
            useStorage(config);
        });

        // WorkerCount = parallel bot runs in this instance (each will hold a browser: memory bound).
        services.AddHangfireServer(options =>
        {
            options.WorkerCount = queue.WorkerCount;
            options.Queues = [BotRunJob.Queue, "default"];
            options.SchedulePollingInterval = TimeSpan.FromSeconds(Math.Clamp(retryDelays.Min(), 1, 15));
        });

        return services;
    }

    /// <summary>Hangfire tables in their own schema (BotQueue:HangfireSchema) of the SaaS database.</summary>
    public static Action<IGlobalConfiguration> UsePostgres(IConfiguration configuration)
    {
        var queue = configuration.GetSection(BotQueueSettings.SectionName).Get<BotQueueSettings>() ?? new BotQueueSettings();
        var connectionString = configuration[$"{SaasDatabaseSettings.SectionName}:{nameof(SaasDatabaseSettings.ConnectionString)}"];
        return config => config.UsePostgreSqlStorage(
            options => options.UseNpgsqlConnection(connectionString),
            new PostgreSqlStorageOptions { SchemaName = queue.HangfireSchema, PrepareSchemaIfNecessary = true });
    }

    /// <summary>Registers the recurring dispatcher (every minute). Idempotent: safe on every start of every instance.</summary>
    public static void ScheduleDispatcher(this IServiceProvider services) =>
        services.GetRequiredService<IRecurringJobManager>().AddOrUpdate<DispatchDueSearchesJob>(
            DispatchDueSearchesJob.RecurringJobId, job => job.RunAsync(CancellationToken.None), Cron.Minutely());
}
