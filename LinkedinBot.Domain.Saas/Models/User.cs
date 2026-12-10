namespace LinkedinBot.Domain.Saas.Models;

/// <summary>
/// SaaS account and owner of all SaaS data (table saas.users). Authentication follows the dotnet-auth skill:
/// own JWT + <see cref="PasswordHash"/> (ASP.NET Core Identity PasswordHasher), no Identity tables.
/// Not used by the local bot (Console/Worker).
/// </summary>
public class User
{
    public const int NAME_MAX_LENGTH = 240;
    public const int EMAIL_MAX_LENGTH = 260;
    public const int PASSWORD_HASH_MAX_LENGTH = 260;

    public long UserId { get; set; }
    public string Name { get; set; } = string.Empty;

    /// <summary>Normalized (trimmed, lower case); unique.</summary>
    public string Email { get; set; } = string.Empty;

    /// <summary>Null for accounts without a password.</summary>
    public string? PasswordHash { get; set; }

    public bool IsActive { get; set; } = true;
    public DateTime CreatedAt { get; set; }
}
