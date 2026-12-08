using LinkedinBot.Domain.Saas.Services.Interfaces;
using LinkedinBot.DTO.Models;
using LinkedinBot.Infra.Interfaces.AppServices;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace LinkedinBot.Domain.Saas.Services;

/// <summary>
/// Turns each user's search interval into queued runs. One active run per user at a time: a user's next
/// search waits until the current run ends (the bot uses one LinkedIn session per user).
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
        var due = await _store.ListDueAsync(now, _settings.MaxDispatchPerMinute);

        var queued = 0;
        foreach (var search in due)
        {
            cancellationToken.ThrowIfCancellationRequested();

            var run = new BotRun
            {
                Id = Guid.NewGuid(),
                UserId = search.UserId,
                SearchPreferenceId = search.SearchPreferenceId,
                Status = BotRunStatus.Queued,
                QueuedAt = now
            };
            await _store.AddRunAsync(run);

            // The interval counts from when the run is queued.
            await _store.SetNextRunAsync(search.SearchPreferenceId, now.AddMinutes(search.IntervalMinutes));

            try
            {
                run.JobId = _queue.Enqueue(run.Id, run.UserId);
            }
            catch (Exception ex)
            {
                // Never leave a run "Queued" without a job: it would block the user's next runs.
                run.Status = BotRunStatus.DeadLetter;
                run.Error = "Could not enqueue the run.";
                run.FinishedAt = DateTime.UtcNow;
                await _store.UpdateRunAsync(run);
                _logger.LogError(ex, "Could not enqueue bot run {RunId}.", run.Id);
                throw;
            }

            await _store.UpdateRunAsync(run);
            queued++;
        }

        if (queued > 0)
            _logger.LogInformation("Queued {Count} bot run(s).", queued);
        return queued;
    }
}
