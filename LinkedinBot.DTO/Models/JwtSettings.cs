namespace LinkedinBot.DTO.Models;

/// <summary>JWT of the SaaS API (skill dotnet-auth). Section "Jwt".</summary>
public class JwtSettings
{
    public const string SectionName = "Jwt";
    public const int DEFAULT_EXPIRATION_DAYS = 90;
    public const int MIN_SECRET_BYTES = 32;

    /// <summary>HS256 signing secret, at least 32 bytes. Only in secrets / env (Jwt__Secret), never in Git.</summary>
    public string Secret { get; set; } = string.Empty;

    public string Issuer { get; set; } = "linkedinbot";
    public string Audience { get; set; } = "linkedinbot";
    public int ExpirationDays { get; set; } = DEFAULT_EXPIRATION_DAYS;
}

/// <summary>Brute-force protection of api/auth. Section "RateLimit".</summary>
public class RateLimitSettings
{
    public const string SectionName = "RateLimit";

    /// <summary>Requests per minute per client IP on api/auth (register/login/me). Default: 10.</summary>
    public int AuthPerMinute { get; set; } = 10;
}
