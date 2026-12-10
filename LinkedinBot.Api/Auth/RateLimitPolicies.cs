namespace LinkedinBot.Api.Auth;

public static class RateLimitPolicies
{
    /// <summary>Brute-force protection of api/auth: RateLimit:AuthPerMinute requests per minute per client IP.</summary>
    public const string AUTH = "auth";
}
