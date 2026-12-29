using LinkedinBot.Domain.Saas.Extensions;
using LinkedinBot.Domain.Saas.Models;
using LinkedinBot.Domain.Saas.Repositories.Interfaces;
using LinkedinBot.Domain.Saas.Services.Interfaces;
using LinkedinBot.DTO.Bot;
using Microsoft.Extensions.Logging;

namespace LinkedinBot.Domain.Saas.Services;

/// <summary>
/// The current user's cloud bot (panel): the repositories only see the current user's rows, so the status never shows
/// another user's searches or runs.
/// </summary>
public class BotService : IBotService
{
    public const int RECENT_RUNS = 20;

    private readonly IBotStateRepository _states;
    private readonly IBotRunRepository _runs;
    private readonly ISearchPreferenceRepository _searches;
    private readonly ILogger<BotService> _logger;

    public BotService(
        IBotStateRepository states,
        IBotRunRepository runs,
        ISearchPreferenceRepository searches,
        ILogger<BotService> logger)
    {
        _states = states;
        _runs = runs;
        _searches = searches;
        _logger = logger;
    }

    public async Task<BotStatusInfo> GetStatusAsync()
    {
        var state = await _states.GetAsync();
        var searches = await _searches.ListAsync();
        var runs = await _runs.ListRecentAsync(RECENT_RUNS);

        return new BotStatusInfo
        {
            Paused = state?.Paused ?? false,
            PausedAt = state?.PausedAt,
            AccessLost = state is { AccessLostAt: { } lostAt, AccessLostReason: { } reason }
                ? new AccessLostInfo { Reason = reason.ToString(), DetectedAt = lostAt }
                : null,
            Searches = searches.Select(ToInfo).ToList(),
            RecentRuns = runs.Select(ToInfo).ToList()
        };
    }

    public async Task<BotStatusInfo> PauseAsync()
    {
        await SetPausedAsync(true);
        return await GetStatusAsync();
    }

    /// <summary>Ends both the user's pause and the stop for a lost LinkedIn access: the next run checks it again.</summary>
    public async Task<BotStatusInfo> ResumeAsync()
    {
        await SetPausedAsync(false);
        await _states.ClearAccessLostAsync(DateTime.UtcNow.TruncateToMicroseconds());
        return await GetStatusAsync();
    }

    private async Task SetPausedAsync(bool paused)
    {
        // Truncated to Postgres precision so the first (in-memory) response equals the later (database) ones.
        var now = DateTime.UtcNow.TruncateToMicroseconds();
        var state = await _states.GetAsync();

        if (state is null)
        {
            // No row = running: resuming a bot that was never paused changes nothing.
            if (paused)
            {
                state = new BotState { Paused = true, PausedAt = now, UpdatedAt = now };
                await _states.InsertAsync(state);
                Log(state, paused);
            }
        }
        else if (state.Paused != paused)
        {
            state.Paused = paused;
            state.PausedAt = paused ? now : null;
            state.UpdatedAt = now;
            await _states.UpdateAsync(state);
            Log(state, paused);
        }
    }

    private void Log(BotState state, bool paused) =>
        _logger.LogInformation("User {UserId} {Action} the cloud bot.", state.UserId, paused ? "paused" : "resumed");

    internal static BotScheduleInfo ToInfo(SearchPreference search) => new()
    {
        SearchPreferenceId = search.SearchPreferenceId,
        Name = search.Name,
        Enabled = search.Enabled,
        SearchIntervalMinutes = search.SearchIntervalMinutes,
        NextRunAt = search.NextRunAt
    };

    internal static BotRunInfo ToInfo(BotRun run) => new()
    {
        BotRunId = run.BotRunId,
        SearchPreferenceId = run.SearchPreferenceId,
        Status = run.Status.ToString(),
        Attempts = run.Attempts,
        Reason = run.Reason,
        QueuedAt = run.QueuedAt,
        StartedAt = run.StartedAt,
        FinishedAt = run.FinishedAt
    };
}
