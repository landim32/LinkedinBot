namespace LinkedinBot.DTO.Models;

/// <summary>
/// Clients that can authenticate. The value is written to the access token "scope" claim.
/// </summary>
public static class AuthScopes
{
    /// <summary>Web panel: full access.</summary>
    public const string Web = "web";

    /// <summary>Browser extension: only endpoints explicitly allowed for the extension.</summary>
    public const string Extension = "extension";

    public static bool IsValid(string? scope) => scope is Web or Extension;
}
