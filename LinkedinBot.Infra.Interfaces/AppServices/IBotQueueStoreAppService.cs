using LinkedinBot.DTO.Bot;
using LinkedinBot.DTO.Models;

namespace LinkedinBot.Infra.Interfaces.AppServices;

/// <summary>
/// SaaS cloud bot (LinkedinBot.CloudWorker only): scheduling data of <b>all</b> users. Deliberately not
/// tenant-filtered — the worker runs outside any user request. Never expose it to API endpoints.
/// </summary>
public interface IBotQueueStoreAppService
{
    /// <summary>
    /// Enabled searches whose NextRunAt is due, of users that are not paused, have no active run and have
    /// both a resume and a LinkedIn session (a run without them cannot work). At most one per user, oldest first.
    /// </summary>
    Task<List<DueSearch>> ListDueAsync(DateTime utcNow, int take);

    Task SetNextRunAsync(Guid searchPreferenceId, DateTime nextRunAt);

    Task<SearchPreference?> GetSearchAsync(Guid searchPreferenceId);
    Task<bool> IsPausedAsync(Guid userId);

    Task AddRunAsync(BotRun run);
    Task<BotRun?> GetRunAsync(Guid runId);
    Task UpdateRunAsync(BotRun run);
}
