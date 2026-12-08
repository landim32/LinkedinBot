using Hangfire;
using Hangfire.Server;
using LinkedinBot.CloudWorker.AppServices;
using LinkedinBot.Domain.Saas.Services.Interfaces;

namespace LinkedinBot.CloudWorker.Jobs;

/// <summary>
/// One bot run of one user. Retries come from the global AutomaticRetry filter (BotQueue:MaxAttempts /
/// RetryDelaysSeconds); after the last attempt the job stays in Hangfire's Failed list and the run is marked
/// DeadLetter. A distributed lock per user guarantees a single run per user across all workers.
/// </summary>
public class BotRunJob
{
    public const string Queue = "bot";

    private readonly JobUserContext _user;
    private readonly IBotRunService _runs;
    private readonly ILogger<BotRunJob> _logger;

    public BotRunJob(JobUserContext user, IBotRunService runs, ILogger<BotRunJob> logger)
    {
        _user = user;
        _runs = runs;
        _logger = logger;
    }

    [Queue(Queue)]
    public async Task RunAsync(Guid runId, Guid userId, PerformContext? context, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(context); // filled in by Hangfire

        // RetryCount is 0 on the first execution.
        var attempt = context.GetJobParameter<int>("RetryCount") + 1;

        using var userLock = context.Connection.AcquireDistributedLock($"linkedinbot:bot-user:{userId}", TimeSpan.FromSeconds(10));

        _user.Set(userId);
        using (_logger.BeginScope(new Dictionary<string, object> { ["UserId"] = userId, ["BotRunId"] = runId }))
        {
            await _runs.ExecuteAsync(runId, attempt, cancellationToken);
        }
    }
}
