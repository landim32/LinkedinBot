using LinkedinBot.DTO.Bot;

namespace LinkedinBot.Domain.Saas.Services.Interfaces;

/// <summary>The current user's cloud bot, as seen from the panel: status, pause and resume.</summary>
public interface IBotService
{
    Task<BotStatusInfo> GetStatusAsync();

    /// <summary>No new runs start while paused; queued runs and retries are skipped. A run already in progress finishes.</summary>
    Task<BotStatusInfo> PauseAsync();

    Task<BotStatusInfo> ResumeAsync();
}
