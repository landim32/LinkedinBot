namespace LinkedinBot.DTO.Models;

/// <summary>Whether the cloud bot can use the user's LinkedIn session.</summary>
public enum LinkedInAccess
{
    /// <summary>Logged in.</summary>
    Confirmed = 0,

    /// <summary>LinkedIn ended the session.</summary>
    SessionExpired = 1,

    /// <summary>LinkedIn asks for a security verification.</summary>
    VerificationRequired = 2,

    /// <summary>LinkedIn refused the stored credentials.</summary>
    LoginRefused = 3,

    /// <summary>It could not be told (network, slow or unknown page).</summary>
    Unconfirmed = 4
}
