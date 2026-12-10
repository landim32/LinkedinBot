using LinkedinBot.Infra.Interfaces.AppServices;

namespace LinkedinBot.Infra.Saas.AppServices;

/// <summary>
/// Scoped current SaaS user (one per request / per background job). Unset (0) matches no user data.
/// </summary>
public class CurrentUserContext : ICurrentUserContext
{
    public long UserId { get; private set; }

    public void SetUser(long userId)
    {
        if (userId <= 0)
            throw new ArgumentOutOfRangeException(nameof(userId), "The user id must be positive.");
        if (UserId != 0 && UserId != userId)
            throw new InvalidOperationException("The current user of this scope is already set to another user.");
        UserId = userId;
    }
}
