using LinkedinBot.Domain.Saas.Models;
using LinkedinBot.DTO.Models;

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

    /// <summary>
    /// Records that the LinkedIn access was lost, only while the session is still
    /// <paramref name="version"/>: false when the user changed it meanwhile (nothing is written). A loss already
    /// recorded is kept as it is.
    /// </summary>
    Task<bool> TryRecordAccessLostAsync(LinkedInSessionVersion version, LinkedInAccess reason, DateTime now);

    /// <summary>
    /// Counts a run whose access could not be confirmed; at <paramref name="maxRuns"/> in a row records the loss and
    /// returns true. Before that, no run of the user starts until <paramref name="retryAt"/>. Same session condition
    /// as <see cref="TryRecordAccessLostAsync"/>.
    /// </summary>
    Task<bool> RecordUnconfirmedAsync(LinkedInSessionVersion version, int maxRuns, DateTime now, DateTime retryAt);

    /// <summary>A confirmed access ends the unconfirmed count and its wait.</summary>
    Task ResetUnconfirmedAsync();

    /// <summary>Removes the loss, the count and the wait; the user's own pause stays. Creates nothing.</summary>
    Task ClearAccessLostAsync(DateTime now);
}
