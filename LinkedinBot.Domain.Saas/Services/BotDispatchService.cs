using LinkedinBot.Domain.Saas.Models;
using LinkedinBot.Domain.Saas.Repositories.Interfaces;
using LinkedinBot.Domain.Saas.Services.Interfaces;
using LinkedinBot.DTO.Models;
using LinkedinBot.Infra.Interfaces.AppServices;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace LinkedinBot.Domain.Saas.Services;

/// <summary>
/// Turns each user's search interval into queued runs. One active run per user at a time: a user's next search waits
/// until the current run ends (the bot uses one LinkedIn session per user). Runs outside any user, through the
/// dispatcher's dedicated cross-user repository.
/// </summary>
public class BotDispatchService : IBotDispatchService
{
    private readonly IBotQueueStoreAppService _store;
    private readonly IBotJobQueueAppService _queue;
    private readonly BotQueueSettings _settings;
    private readonly ILogger<BotDispatchService> _logger;

    public BotDispatchService(
        IBotQueueStoreAppService store,
        IBotJobQueueAppService queue,
        IOptions<BotQueueSettings> settings,
        ILogger<BotDispatchService> logger)
    {
        _store = store;
        _queue = queue;
        _settings = settings.Value;
        _logger = logger;
    }

    public async Task<int> DispatchDueAsync(CancellationToken cancellationToken = default)
    {
        var now = DateTime.UtcNow;

        // A run whose job died before finishing (worker killed, failure before it started) would block its user forever.
        var abandoned = await _store.AbandonStaleRunsAsync(now - _settings.MaxRunLifetime(), now);
        if (abandoned > 0)
            _logger.LogWarning("Moved {Count} abandoned bot run(s) to the dead-letter.", abandoned);

        var due = await _store.ListDueAsync(now, _settings.MaxDispatchPerMinute);

        var queued = 0;
        foreach (var search in due)
        {
            cancellationToken.ThrowIfCancellationRequested();
            if (await TryQueueAsync(search, now))
                queued++;
        }

        if (queued > 0)
            _logger.LogInformation("Queued {Count} bot run(s).", queued);
        return queued;
    }

    /// <summary>
    /// Queues one search. A failure here is logged and only skips this search (it is tried again on the next dispatch,
    /// since its next run is moved only after the job is queued); the rest of the batch goes on.
    /// </summary>
    private async Task<bool> TryQueueAsync(DueSearch search, DateTime now)
    {
        var run = new BotRun
        {
            UserId = search.UserId,
            SearchPreferenceId = search.SearchPreferenceId,
            Status = BotRunStatus.Queued,
            QueuedAt = now
        };

        try
        {
            if (!await _store.TryAddRunAsync(run))
            {
                _logger.LogDebug("User {UserId} already has an active bot run; search {SearchPreferenceId} waits.",
                    search.UserId, search.SearchPreferenceId);
                return false;
            }
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Could not create the bot run of search {SearchPreferenceId}.", search.SearchPreferenceId);
            return false;
        }

        try
        {
            run.JobId = _queue.Enqueue(run.BotRunId, run.UserId);
        }
        catch (Exception ex)
        {
            // Never leave a run "Queued" without a job: it would block the user's next runs.
            _logger.LogError(ex, "Could not enqueue bot run {BotRunId}; the search is tried again on the next dispatch.", run.BotRunId);
            await TryDeleteAsync(run);
            return false;
        }

        try
        {
            await _store.UpdateRunAsync(run);
            // The interval counts from when the run is queued.
            await _store.SetNextRunAsync(search.SearchPreferenceId, now.AddMinutes(search.SearchIntervalMinutes));
        }
        catch (Exception ex)
        {
            // The job is queued and will run; at worst this search is due again right after the run ends.
            _logger.LogError(ex, "Bot run {BotRunId} was queued but its bookkeeping failed.", run.BotRunId);
        }

        return true;
    }

    private async Task TryDeleteAsync(BotRun run)
    {
        try
        {
            await _store.DeleteRunAsync(run);
        }
        catch (Exception ex)
        {
            // Left active without a job: the stale-run sweep moves it to the dead-letter later.
            _logger.LogError(ex, "Could not remove bot run {BotRunId} that was not queued.", run.BotRunId);
        }
    }
}
