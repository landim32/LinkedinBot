namespace LinkedinBot.Infra.Interfaces.AppServices;

/// <summary>
/// SaaS: id of the user the current operation runs for (0 = no user, which matches no user data).
/// All SaaS user-owned data is written with and filtered by this id.
/// </summary>
public interface ICurrentUserAccessor
{
    long UserId { get; }
}

/// <summary>
/// SaaS: the per-scope current user, set once by the host: the API from the JWT "sub" claim, a background
/// job from its own payload. Never from the request body, query or headers.
/// </summary>
public interface ICurrentUserContext : ICurrentUserAccessor
{
    /// <summary>Sets the user of this scope. Setting a different user in the same scope throws.</summary>
    void SetUser(long userId);
}
