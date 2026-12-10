namespace LinkedinBot.Domain.Saas.Models;

/// <summary>
/// SaaS: the user's LinkedIn session for the cloud bot (table saas.linkedin_sessions, one per user). Preferred: the
/// Playwright storage state (LinkedIn cookies), so no password is stored; e-mail/password are optional. Every secret
/// is stored only encrypted, bound to the user and to the field (IUserDataProtector). The local bot keeps using its
/// browser profile folder (Browser:UserDataDir) instead.
/// </summary>
public class LinkedInSession
{
    /// <summary>Max characters of the filtered storage state JSON (bigger bodies get 413).</summary>
    public const int STORAGE_STATE_MAX_CHARACTERS = 256 * 1024;

    public const int EMAIL_MAX_CHARACTERS = 254;
    public const int PASSWORD_MAX_CHARACTERS = 200;

    // Column sizes of the encrypted values (varchar with MaxLength, constitution).
    public static readonly int ENCRYPTED_STORAGE_STATE_MAX_LENGTH = UserResume.EncryptedMaxLength(STORAGE_STATE_MAX_CHARACTERS);
    public static readonly int ENCRYPTED_EMAIL_MAX_LENGTH = UserResume.EncryptedMaxLength(EMAIL_MAX_CHARACTERS);
    public static readonly int ENCRYPTED_PASSWORD_MAX_LENGTH = UserResume.EncryptedMaxLength(PASSWORD_MAX_CHARACTERS);

    public long LinkedInSessionId { get; set; }
    public long UserId { get; set; }

    /// <summary>Encrypted Playwright storage state: only *.linkedin.com cookies and origins.</summary>
    public string? EncryptedStorageState { get; set; }

    /// <summary>Expiry (UTC) of the LinkedIn login cookie (li_at), when known.</summary>
    public DateTime? StorageStateExpiresAt { get; set; }

    public int CookieCount { get; set; }

    /// <summary>Encrypted LinkedIn e-mail (optional: only if the user chooses to store the credentials).</summary>
    public string? EncryptedEmail { get; set; }

    /// <summary>Encrypted LinkedIn password (optional). Never returned by the API nor logged.</summary>
    public string? EncryptedPassword { get; set; }

    public DateTime CreatedAt { get; set; }
    public DateTime UpdatedAt { get; set; }

    public bool IsEmpty => EncryptedStorageState is null && EncryptedEmail is null && EncryptedPassword is null;
}
