using LinkedinBot.Domain.Saas.Services.Interfaces;
using LinkedinBot.DTO.Models;
using LinkedinBot.Infra.Interfaces.AppServices;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace LinkedinBot.Domain.Saas.Services;

public class BotRunService : IBotRunService
{
    public const int MAX_ERROR_LENGTH = 500;

    private readonly IBotQueueStoreAppService _store;
    private readonly ICloudBotRunAppService _runner;
    private readonly BotQueueSettings _settings;
    private readonly ILogger<BotRunService> _logger;

    public BotRunService(
        IBotQueueStoreAppService store,
        ICloudBotRunAppService runner,
        IOptions<BotQueueSettings> settings,
        ILogger<BotRunService> logger)
    {
        _store = store;
        _runner = runner;
        _settings = settings.Value;
        _logger = logger;
    }

    public async Task ExecuteAsync(Guid runId, int attempt, CancellationToken cancellationToken)
    {
        var run = await _store.GetRunAsync(runId);
        if (run is null || !run.IsActive)
        {
            // Already finished (or the search/user was deleted): nothing to do.
            _logger.LogInformation("Bot run {RunId} is no longer active; ignoring.", runId);
            return;
        }

        var search = await _store.GetSearchAsync(run.SearchPreferenceId);
        if (search is null || !search.Enabled)
        {
            await FinishAsync(run, BotRunStatus.Skipped, "The search was disabled or deleted.");
            return;
        }

        if (await _store.IsPausedAsync(run.UserId))
        {
            await FinishAsync(run, BotRunStatus.Skipped, "The bot is paused.");
            return;
        }

        run.Status = BotRunStatus.Running;
        run.Attempts = attempt;
        run.StartedAt = DateTime.UtcNow;
        run.FinishedAt = null;
        await _store.UpdateRunAsync(run);
        _logger.LogInformation("Bot run {RunId} started for user {UserId} (attempt {Attempt}/{Max}).",
            run.Id, run.UserId, attempt, _settings.MaxAttempts);

        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        timeout.CancelAfter(TimeSpan.FromMinutes(_settings.RunTimeoutMinutes));

        try
        {
            var result = await _runner.RunAsync(search, timeout.Token);
            await FinishAsync(run, result.SkipReason is null ? BotRunStatus.Succeeded : BotRunStatus.Skipped, result.SkipReason);
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            // Worker shutting down: the queue runs the job again later; this is not a failed attempt.
            run.Status = BotRunStatus.Queued;
            await _store.UpdateRunAsync(run);
            throw;
        }
        catch (Exception ex)
        {
            var message = ex is OperationCanceledException
                ? $"Timed out after {_settings.RunTimeoutMinutes} minutes."
                : ex.Message;
            var last = attempt >= _settings.MaxAttempts;

            run.Status = last ? BotRunStatus.DeadLetter : BotRunStatus.Retrying;
            run.Error = Truncate(message);
            run.FinishedAt = last ? DateTime.UtcNow : null;
            await _store.UpdateRunAsync(run);

            if (last)
                _logger.LogError(ex, "Bot run {RunId} failed on the last attempt ({Attempt}); moved to dead-letter.", run.Id, attempt);
            else
                _logger.LogWarning(ex, "Bot run {RunId} failed (attempt {Attempt}/{Max}); will retry.", run.Id, attempt, _settings.MaxAttempts);

            throw;
        }
    }

    private async Task FinishAsync(BotRun run, BotRunStatus status, string? reason)
    {
        run.Status = status;
        run.Error = Truncate(reason);
        run.FinishedAt = DateTime.UtcNow;
        await _store.UpdateRunAsync(run);
        _logger.LogInformation("Bot run {RunId} finished: {Status}{Reason}.", run.Id, status, reason is null ? "" : $" ({reason})");
    }

    private static string? Truncate(string? value) =>
        value is null || value.Length <= MAX_ERROR_LENGTH ? value : value[..MAX_ERROR_LENGTH];
}
