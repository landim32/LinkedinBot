namespace LinkedinBot.DTO.LinkedInSessions;

// JSON uses the ASP.NET Core camelCase policy (constitution: no [JsonPropertyName] unless needed).

/// <summary>What the API shows about the user's LinkedIn session: never a secret. Dates are UTC.</summary>
public class LinkedInSessionInfo
{
    public bool HasStorageState { get; set; }

    /// <summary>Expiry of the LinkedIn login cookie (li_at), when known.</summary>
    public DateTime? StorageStateExpiresAt { get; set; }

    public int CookieCount { get; set; }

    public bool HasCredentials { get; set; }

    /// <summary>E-mail of the stored credentials, masked (e.g. "ma***@example.com").</summary>
    public string? MaskedEmail { get; set; }

    public DateTime UpdatedAt { get; set; }
}

/// <summary>
/// Body of PUT api/linkedin-session/credentials (optional LinkedIn login). Both values are part of the credential:
/// <see cref="ToString"/> prints neither (e.g. if a request gets logged).
/// </summary>
public class LinkedInCredentialsInfo
{
    public string Email { get; set; } = string.Empty;
    public string Password { get; set; } = string.Empty;

    public override string ToString() => "LinkedInCredentialsInfo { Email = ***, Password = *** }";
}

/// <summary>Decrypted LinkedIn credentials for the cloud bot. <see cref="ToString"/> prints neither value.</summary>
public record LinkedInCredentials(string Email, string Password)
{
    public override string ToString() => "LinkedInCredentials { Email = ***, Password = *** }";
}
