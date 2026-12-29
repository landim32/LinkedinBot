using LinkedinBot.Domain.Saas.Models;
using LinkedinBot.Domain.Saas.Repositories.Interfaces;
using LinkedinBot.Domain.Saas.Services.Interfaces;
using LinkedinBot.DTO.Models;
using LinkedinBot.Infra.Interfaces.AppServices;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace LinkedinBot.Domain.Saas.Services;

/// <summary>
/// Executes one run inside the job scope of its user: the run, the search and the pause switch are read through the
/// user-filtered repositories. Failures are recorded with fixed reasons (<see cref="BotRun"/> REASON_*); the exception
/// detail goes only to the log.
/// </summary>
public class BotRunService : IBotRunService
{
    private readonly IBotRunRepository _runs;
    private readonly ISearchPreferenceRepository _searches;
    private readonly IBotStateRepository _states;
    private readonly ICloudBotRunAppService _runner;
    private readonly BotQueueSettings _settings;
    private readonly ILogger<BotRunService> _logger;

    public BotRunService(
        IBotRunRepository runs,
        ISearchPreferenceRepository searches,
        IBotStateRepository states,
        ICloudBotRunAppService runner,
        IOptions<BotQueueSettings> settings,
        ILogger<BotRunService> logger)
    {
        _runs = runs;
        _searches = searches;
        _states = states;
        _runner = runner;
        _settings = settings.Value;
        _logger = logger;
    }

    public async Task ExecuteAsync(long botRunId, int attempt, CancellationToken cancellationToken)
    {
        var run = await _runs.GetByIdAsync(botRunId);
        if (run is null || !run.IsActive)
        {
            // Already finished or abandoned (or not this job's user): nothing to do.
            _logger.LogInformation("Bot run {BotRunId} is no longer active; ignoring.", botRunId);
            return;
        }

        var search = run.SearchPreferenceId is { } searchId ? await _searches.GetByIdAsync(searchId) : null;
        if (search is null || !search.Enabled)
        {
            await FinishAsync(run, BotRunStatus.Skipped, BotRun.REASON_SEARCH_UNAVAILABLE);
            return;
        }

        var state = await _states.GetAsync();
        if (state?.Paused == true)
        {
            await FinishAsync(run, BotRunStatus.Skipped, BotRun.REASON_PAUSED);
            return;
        }

        if (state?.AccessLostReason is { } lost)
        {
            await FinishAsync(run, BotRunStatus.Skipped, LinkedInAccessService.ReasonOf(lost));
            return;
        }

        run.Status = BotRunStatus.Running;
        run.Attempts = attempt;
        run.Reason = null;
        run.StartedAt = DateTime.UtcNow;
        run.FinishedAt = null;
        await _runs.UpdateAsync(run);
        _logger.LogInformation("Bot run {BotRunId} started for user {UserId} (attempt {Attempt}/{Max}).",
            run.BotRunId, run.UserId, attempt, _settings.MaxAttempts);

        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        timeout.CancelAfter(TimeSpan.FromMinutes(_settings.RunTimeoutMinutes));

        try
        {
            var result = await _runner.RunAsync(search.SearchPreferenceId, timeout.Token);
            await FinishAsync(run, result.SkipReason is null ? BotRunStatus.Succeeded : BotRunStatus.Skipped, result.SkipReason);
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            // Worker shutting down: the queue runs the job again later; this is not a failed attempt.
            run.Status = BotRunStatus.Queued;
            await _runs.UpdateAsync(run);
            throw;
        }
        catch (Exception ex)
        {
            var timedOut = ex is OperationCanceledException;
            var last = attempt >= _settings.MaxAttempts;
            await RecordFailureAsync(run, attempt, timedOut
                ? (last ? BotRun.REASON_TIMED_OUT : BotRun.REASON_TIMED_OUT_WILL_RETRY)
                : (last ? BotRun.REASON_FAILED : BotRun.REASON_FAILED_WILL_RETRY));

            if (last)
                _logger.LogError(ex, "Bot run {BotRunId} failed on the last attempt ({Attempt}); moved to dead-letter.", run.BotRunId, attempt);
            else
                _logger.LogWarning(ex, "Bot run {BotRunId} failed (attempt {Attempt}/{Max}); will retry.", run.BotRunId, attempt, _settings.MaxAttempts);

            throw;
        }
    }

    public async Task RecordFailedAttemptAsync(long botRunId, int attempt)
    {
        var run = await _runs.GetByIdAsync(botRunId);
        if (run is null || !run.IsActive)
            return;

        var last = attempt >= _settings.MaxAttempts;
        await RecordFailureAsync(run, attempt, last ? BotRun.REASON_FAILED : BotRun.REASON_FAILED_WILL_RETRY);
        _logger.LogWarning("Bot run {BotRunId} could not start (attempt {Attempt}/{Max}){Outcome}.",
            run.BotRunId, attempt, _settings.MaxAttempts, last ? "; moved to dead-letter" : "; will retry");
    }

    private async Task RecordFailureAsync(BotRun run, int attempt, string reason)
    {
        var last = attempt >= _settings.MaxAttempts;
        run.Status = last ? BotRunStatus.DeadLetter : BotRunStatus.Retrying;
        run.Attempts = Math.Max(run.Attempts, attempt);
        run.Reason = reason;
        run.FinishedAt = last ? DateTime.UtcNow : null;
        await _runs.UpdateAsync(run);
    }

    private async Task FinishAsync(BotRun run, BotRunStatus status, string? reason)
    {
        run.Status = status;
        run.Reason = Truncate(reason);
        run.FinishedAt = DateTime.UtcNow;
        await _runs.UpdateAsync(run);
        _logger.LogInformation("Bot run {BotRunId} finished: {Status}.", run.BotRunId, status);
    }

    private static string? Truncate(string? value) =>
        value is null || value.Length <= BotRun.REASON_MAX_LENGTH ? value : value[..BotRun.REASON_MAX_LENGTH];
}
