using LinkedinBot.Domain.Saas.Models;

namespace LinkedinBot.Domain.Saas.Repositories.Interfaces;

/// <summary>
/// The current user's bot switch: reads only see the current user's row (global query filter). Writes without a
/// current user throw UnauthorizedException.
/// </summary>
public interface IBotStateRepository
{
    /// <summary>Null when the current user never paused the bot.</summary>
    Task<BotState?> GetAsync();

    /// <summary>
    /// Inserts the current user's state (sets <see cref="BotState.UserId"/>). One per user (unique index): a concurrent
    /// first save that loses throws ConflictException (409).
    /// </summary>
    Task InsertAsync(BotState state);

    /// <summary>Saves a state read through <see cref="GetAsync"/>.</summary>
    Task UpdateAsync(BotState state);
}
