namespace LinkedinBot.Api.Auth;

public static class RateLimitPolicies
{
    /// <summary>Brute-force protection of /api/auth: Auth:RateLimitPerMinute requests per minute per client IP.</summary>
    public const string Auth = "auth";

    /// <summary>Resume upload/regeneration calls the AI (cost): ResumeUpload:RateLimitPer10Minutes per user.</summary>
    public const string ResumeUpload = "resume-upload";
}
