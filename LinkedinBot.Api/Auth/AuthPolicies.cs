namespace LinkedinBot.Api.Auth;

public static class AuthPolicies
{
    /// <summary>
    /// Endpoints the browser extension may call (web panel tokens are accepted too).
    /// Everything else uses the default policy, which requires a web panel token.
    /// </summary>
    public const string Extension = "Extension";

    public const string ScopeClaim = "scope";
}
