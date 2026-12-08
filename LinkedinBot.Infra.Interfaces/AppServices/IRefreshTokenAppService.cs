using LinkedinBot.DTO.Models;

namespace LinkedinBot.Infra.Interfaces.AppServices;

/// <summary>
/// Refresh token persistence. Not tenant-filtered: lookups happen before the user is known
/// (the token itself identifies the user), so callers must only work with hashes they received.
/// </summary>
public interface IRefreshTokenAppService
{
    Task AddAsync(RefreshToken token);
    Task<RefreshToken?> FindByHashAsync(string tokenHash);
    Task UpdateAsync(RefreshToken token);

    /// <summary>Revokes every active token of the user (optionally only for one scope). Returns how many.</summary>
    Task<int> RevokeAllAsync(Guid userId, string? scope, DateTime utcNow);
}
