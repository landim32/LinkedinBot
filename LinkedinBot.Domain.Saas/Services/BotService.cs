using LinkedinBot.Domain.Saas.Services.Interfaces;
using LinkedinBot.DTO.Bot;
using LinkedinBot.DTO.Models;
using LinkedinBot.Infra.Interfaces.AppServices;
using Microsoft.Extensions.Logging;

namespace LinkedinBot.Domain.Saas.Services;

public class BotService : IBotService
{
    public const int RECENT_RUNS = 20;

    private readonly IBotStateAppService _states;
    private readonly IBotRunAppService _runs;
    private readonly ISearchPreferenceAppService _searches;
    private readonly ICurrentUserAccessor _currentUser;
    private readonly ILogger<BotService> _logger;

    public BotService(
        IBotStateAppService states,
        IBotRunAppService runs,
        ISearchPreferenceAppService searches,
        ICurrentUserAccessor currentUser,
        ILogger<BotService> logger)
    {
        _states = states;
        _runs = runs;
        _searches = searches;
        _currentUser = currentUser;
        _logger = logger;
    }

    public async Task<BotStatusInfo> GetStatusAsync()
    {
        var state = await _states.GetAsync();
        var searches = (await _searches.ListAsync())
            .Select(s => new BotScheduleInfo(s.Id, s.Name, s.Enabled, s.SearchIntervalMinutes, s.NextRunAt))
            .ToList();
        var runs = (await _runs.ListRecentAsync(RECENT_RUNS)).Select(BotRunInfo.From).ToList();

        return new BotStatusInfo(state?.Paused ?? false, state?.PausedAt, searches, runs);
    }

    public Task<BotStatusInfo> PauseAsync() => SetPausedAsync(true);

    public Task<BotStatusInfo> ResumeAsync() => SetPausedAsync(false);

    private async Task<BotStatusInfo> SetPausedAsync(bool paused)
    {
        var now = DateTime.UtcNow;
        var state = await _states.GetAsync() ?? new BotState { UserId = _currentUser.UserId };

        if (state.Paused != paused)
        {
            state.Paused = paused;
            state.PausedAt = paused ? now : null;
            state.UpdatedAt = now;
            await _states.SaveAsync(state);
            _logger.LogInformation("User {UserId} {Action} the cloud bot.", state.UserId, paused ? "paused" : "resumed");
        }

        return await GetStatusAsync();
    }
}
