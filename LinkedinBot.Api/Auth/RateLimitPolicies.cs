namespace LinkedinBot.Api.Auth;

public static class RateLimitPolicies
{
    /// <summary>Brute-force protection of api/auth: RateLimit:AuthPerMinute requests per minute per client IP.</summary>
    public const string AUTH = "auth";

    /// <summary>Resume upload/regeneration calls the AI (cost): RateLimit:ResumePer10Minutes per user.</summary>
    public const string RESUME = "resume";
}
