using LinkedinBot.Domain.Saas.Extensions;
using LinkedinBot.Domain.Saas.Models;
using LinkedinBot.Domain.Saas.Repositories.Interfaces;
using LinkedinBot.Domain.Saas.Services.Interfaces;
using LinkedinBot.DTO.Models;
using LinkedinBot.Infra.Interfaces.AppServices;
using Microsoft.Extensions.Logging;

namespace LinkedinBot.Domain.Saas.Services;

/// <summary>
/// Decides when a lost LinkedIn access stops the user's bot: at once for an expired session, a verification or a
/// refused login; only after <see cref="MAX_UNCONFIRMED_RUNS"/> runs in a row, at least
/// <see cref="UNCONFIRMED_RETRY_DELAY"/> apart, when it could not be told.
/// </summary>
public class LinkedInAccessService : ILinkedInAccessService
{
    public const int MAX_UNCONFIRMED_RUNS = 3;

    /// <summary>
    /// Wait before the user's next run after an unconfirmed access: a short network failure does not use up the runs
    /// of several due searches, and the password is not sent again right away.
    /// </summary>
    public static readonly TimeSpan UNCONFIRMED_RETRY_DELAY = TimeSpan.FromMinutes(30);

    private readonly IBotStateRepository _states;
    private readonly ICurrentUserAccessor _currentUser;
    private readonly ILogger<LinkedInAccessService> _logger;

    public LinkedInAccessService(IBotStateRepository states, ICurrentUserAccessor currentUser,
        ILogger<LinkedInAccessService> logger)
    {
        _states = states;
        _currentUser = currentUser;
        _logger = logger;
    }

    public async Task<string?> ReportAsync(LinkedInAccess access, LinkedInSessionVersion? version)
    {
        if (access == LinkedInAccess.Confirmed)
        {
            await _states.ResetUnconfirmedAsync();
            return null;
        }

        var now = DateTime.UtcNow.TruncateToMicroseconds();
        if (access == LinkedInAccess.Unconfirmed)
        {
            var stopped = version is not null
                && await _states.RecordUnconfirmedAsync(version, MAX_UNCONFIRMED_RUNS, now, now + UNCONFIRMED_RETRY_DELAY);
            Log(access, stopped);
            return stopped ? BotRun.REASON_ACCESS_UNCONFIRMED_PAUSED : BotRun.REASON_ACCESS_UNCONFIRMED;
        }

        // False = the user already replaced the session this run used: nothing to stop.
        var recorded = version is not null && await _states.TryRecordAccessLostAsync(version, access, now);
        Log(access, recorded);
        return ReasonOf(access);
    }

    /// <summary>The run reason of a user stopped by <paramref name="access"/>.</summary>
    public static string ReasonOf(LinkedInAccess access) => access switch
    {
        LinkedInAccess.SessionExpired => BotRun.REASON_SESSION_EXPIRED,
        LinkedInAccess.VerificationRequired => BotRun.REASON_VERIFICATION_REQUIRED,
        LinkedInAccess.LoginRefused => BotRun.REASON_LOGIN_REFUSED,
        LinkedInAccess.Unconfirmed => BotRun.REASON_ACCESS_UNCONFIRMED_PAUSED,
        _ => throw new ArgumentOutOfRangeException(nameof(access), access, "Not a lost access.")
    };

    private void Log(LinkedInAccess access, bool stopped) =>
        _logger.LogWarning("LinkedIn access of user {UserId}: {Access} (bot stopped: {Stopped}).",
            _currentUser.UserId, access, stopped);
}
