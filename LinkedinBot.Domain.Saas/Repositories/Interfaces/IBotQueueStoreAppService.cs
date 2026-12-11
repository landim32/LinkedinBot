using LinkedinBot.Domain.Saas.Models;

namespace LinkedinBot.Domain.Saas.Repositories.Interfaces;

/// <summary>
/// The dedicated repository of the CloudWorker dispatcher (constitution, "Isolamento de Dados por Usuário"): the only
/// place that reads across users (<c>IgnoreQueryFilters()</c>), because the dispatcher runs outside any user. Registered
/// only by <c>RegisterCloudBot()</c>; never used by the API.
/// </summary>
public interface IBotQueueStoreAppService
{
    /// <summary>
    /// Enabled searches whose next run is due, of users that are not paused, have no active run and have both a resume
    /// and a LinkedIn session (a run without them cannot work). At most one per user, oldest first.
    /// </summary>
    Task<List<DueSearch>> ListDueAsync(DateTime utcNow, int take);

    /// <summary>
    /// Inserts a queued run (fills the id). Returns false, without inserting, when the user already has an active run
    /// (partial unique index), e.g. another dispatcher got there first.
    /// </summary>
    Task<bool> TryAddRunAsync(BotRun run);

    /// <summary>Saves a run added through <see cref="TryAddRunAsync"/>.</summary>
    Task UpdateRunAsync(BotRun run);

    /// <summary>Removes a run added through <see cref="TryAddRunAsync"/> that could not be queued.</summary>
    Task DeleteRunAsync(BotRun run);

    Task SetNextRunAsync(long searchPreferenceId, DateTime nextRunAt);

    /// <summary>
    /// Moves to dead-letter, with <see cref="BotRun.REASON_ABANDONED"/>, every run still active that was queued before
    /// <paramref name="queuedBefore"/>, so the user is not blocked forever. Returns how many.
    /// </summary>
    Task<int> AbandonStaleRunsAsync(DateTime queuedBefore, DateTime utcNow);
}
