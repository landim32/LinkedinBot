namespace LinkedinBot.DTO.Models;

/// <summary>
/// Long-lived token used to obtain new access tokens. Only the SHA-256 hash of the token is stored.
/// Tokens are rotated on every use: the used token is revoked and points to its replacement.
/// </summary>
public class RefreshToken
{
    public Guid Id { get; set; }
    public Guid UserId { get; set; }

    /// <summary>Base64 SHA-256 hash of the token value sent to the client.</summary>
    public string TokenHash { get; set; } = string.Empty;

    /// <summary>Client the token was issued to (see <see cref="AuthScopes"/>); preserved on refresh.</summary>
    public string Scope { get; set; } = string.Empty;

    public DateTime CreatedAt { get; set; }
    public DateTime ExpiresAt { get; set; }
    public DateTime? RevokedAt { get; set; }
    public string? ReplacedByTokenHash { get; set; }

    public bool IsActive(DateTime utcNow) => RevokedAt is null && ExpiresAt > utcNow;
}
