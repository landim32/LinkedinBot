using Hangfire;
using Hangfire.Server;
using LinkedinBot.Domain.Saas.Services.Interfaces;
using LinkedinBot.DTO.Models;
using LinkedinBot.Infra.Interfaces.AppServices;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace LinkedinBot.Infra.Saas.Jobs;

/// <summary>
/// Hangfire job: one bot run of one user, in its own DI scope. It sets the run's user on the scope before touching any
/// data, so every repository sees only that user's rows. Retries come from the global AutomaticRetry filter
/// (BotQueue:MaxAttempts / RetryDelaysSeconds); after the last attempt the job stays in Hangfire's Failed list and the
/// run is DeadLetter. A distributed lock per user guarantees a single run per user across all workers. The guarantee
/// holds because the lock lives <see cref="BotQueueSettings.UserLockTimeout"/> (BotQueue:RunTimeoutMinutes + 5 min,
/// the storage's DistributedLockTimeout) and Hangfire keeps renewing the job's reservation while it runs (sliding
/// invisibility timeout), so a long run is never handed to a second worker. See SaasInitializer.CloudBotStorageOptions.
/// </summary>
public class BotRunJob
{
    public static readonly TimeSpan LOCK_TIMEOUT = TimeSpan.FromSeconds(10);

    private readonly ICurrentUserContext _currentUser;
    private readonly IBotRunService _runs;
    private readonly BotQueueSettings _settings;
    private readonly ILogger<BotRunJob> _logger;

    public BotRunJob(ICurrentUserContext currentUser, IBotRunService runs, IOptions<BotQueueSettings> settings, ILogger<BotRunJob> logger)
    {
        _currentUser = currentUser;
        _runs = runs;
        _settings = settings.Value;
        _logger = logger;
    }

    public static string LockResource(long userId) => $"linkedinbot:bot-user:{userId}";

    /// <param name="context">Filled in by Hangfire (pass null when enqueuing).</param>
    /// <param name="cancellationToken">Replaced by Hangfire with the server shutdown token.</param>
    [Queue(BotQueueSettings.BOT_RUN_QUEUE)]
    public Task RunAsync(long botRunId, long userId, PerformContext? context, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(context);

        // RetryCount is 0 on the first execution.
        var attempt = context.GetJobParameter<int>("RetryCount") + 1;
        return ExecuteAsync(botRunId, userId, attempt, () => context.Connection.AcquireDistributedLock(LockResource(userId), LOCK_TIMEOUT), cancellationToken);
    }

    /// <summary>The job without Hangfire's context: <paramref name="acquireUserLock"/> returns the user's lock.</summary>
    internal async Task ExecuteAsync(long botRunId, long userId, int attempt, Func<IDisposable> acquireUserLock, CancellationToken cancellationToken)
    {
        _currentUser.SetUser(userId);
        using var logScope = _logger.BeginScope(new Dictionary<string, object> { ["UserId"] = userId, ["BotRunId"] = botRunId });

        IDisposable userLock;
        try
        {
            userLock = acquireUserLock();
        }
        catch (Exception ex)
        {
            // Failed before the run started: record the attempt, or the run would stay active and block the user.
            _logger.LogWarning(ex, "Could not lock user {UserId} for bot run {BotRunId}.", userId, botRunId);
            await _runs.RecordFailedAttemptAsync(botRunId, attempt);
            throw;
        }

        using (userLock)
        {
            _logger.LogDebug("Bot run {BotRunId}: attempt {Attempt}/{Max}.", botRunId, attempt, _settings.MaxAttempts);
            await _runs.ExecuteAsync(botRunId, attempt, cancellationToken);
        }
    }
}
