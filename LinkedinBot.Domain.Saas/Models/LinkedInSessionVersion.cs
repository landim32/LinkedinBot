namespace LinkedinBot.Domain.Saas.Models;

/// <summary>
/// Identifies a user's LinkedIn session exactly as the user left it: the row and the moment of its last change.
/// A bot run reads it before it takes the session's cookies and hands it back when it wants to keep the refreshed
/// cookies, so a session the user disconnected, replaced or edited meanwhile is never overwritten. Re-encrypting the
/// session with a newer key (key rotation) does not change <see cref="UpdatedAt"/>, so it does not count as a change.
/// </summary>
/// <param name="LinkedInSessionId">The row's id; a disconnected and reconnected session gets a new one.</param>
/// <param name="UpdatedAt">The row's last change by the user (UTC, as read from the database).</param>
public sealed record LinkedInSessionVersion(long LinkedInSessionId, DateTime UpdatedAt);
