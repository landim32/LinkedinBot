namespace LinkedinBot.DTO.Models;

/// <summary>
/// SaaS: the user's LinkedIn session for the cloud bot (one per user). Every secret is encrypted with
/// ASP.NET Data Protection, bound to the user; plain values never reach the database or the logs.
/// The local bot keeps using its browser profile folder (Browser:UserDataDir) instead.
/// </summary>
public class LinkedInSession
{
    public Guid Id { get; set; }
    public Guid UserId { get; set; }

    /// <summary>Encrypted Playwright storage state (LinkedIn cookies + local storage). Preferred: no password needed.</summary>
    public string? EncryptedStorageState { get; set; }

    /// <summary>Expiry of the LinkedIn auth cookie (li_at), when known.</summary>
    public DateTime? StorageStateExpiresAt { get; set; }

    public int CookieCount { get; set; }

    /// <summary>Encrypted LinkedIn e-mail and password (optional, only if the user chooses to store them).</summary>
    public string? EncryptedEmail { get; set; }
    public string? EncryptedPassword { get; set; }

    public DateTime CreatedAt { get; set; }
    public DateTime UpdatedAt { get; set; }
}

/// <summary>What the API may show about a session (never secrets).</summary>
public record LinkedInSessionStatus(
    bool HasStorageState,
    DateTime? StorageStateExpiresAt,
    int CookieCount,
    bool HasCredentials,
    string? MaskedEmail,
    DateTime UpdatedAt);

/// <summary>Decrypted LinkedIn credentials. ToString never prints the password.</summary>
public record LinkedInCredentials(string Email, string Password)
{
    public override string ToString() => $"LinkedInCredentials {{ Email = {Email}, Password = *** }}";
}
