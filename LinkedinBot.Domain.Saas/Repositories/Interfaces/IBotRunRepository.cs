using LinkedinBot.Domain.Saas.Models;

namespace LinkedinBot.Domain.Saas.Repositories.Interfaces;

/// <summary>
/// The current user's bot runs (global query filter): read by the panel, and by a CloudWorker job once it has set the
/// run's user.
/// </summary>
public interface IBotRunRepository
{
    /// <summary>Most recent first.</summary>
    Task<List<BotRun>> ListRecentAsync(int take);

    /// <summary>Null when it does not exist or belongs to another user.</summary>
    Task<BotRun?> GetByIdAsync(long botRunId);

    /// <summary>Saves a run read through <see cref="GetByIdAsync"/>.</summary>
    Task UpdateAsync(BotRun run);
}
