using LinkedinBot.DTO.Models;
using LinkedinBot.Infra.Interfaces.AppServices;
using LinkedinBot.Infra.Saas.Data;
using Microsoft.EntityFrameworkCore;

namespace LinkedinBot.Infra.Saas.Repositories;

public class SaasRefreshTokenRepository : IRefreshTokenAppService
{
    private readonly SaasDbContext _context;

    public SaasRefreshTokenRepository(SaasDbContext context)
    {
        _context = context;
    }

    public async Task AddAsync(RefreshToken token)
    {
        _context.RefreshTokens.Add(token);
        await _context.SaveChangesAsync();
    }

    public Task<RefreshToken?> FindByHashAsync(string tokenHash) =>
        _context.RefreshTokens.FirstOrDefaultAsync(t => t.TokenHash == tokenHash);

    public async Task UpdateAsync(RefreshToken token)
    {
        _context.RefreshTokens.Update(token);
        await _context.SaveChangesAsync();
    }

    public Task<int> RevokeAllAsync(Guid userId, string? scope, DateTime utcNow) =>
        _context.RefreshTokens
            .Where(t => t.UserId == userId && t.RevokedAt == null && (scope == null || t.Scope == scope))
            .ExecuteUpdateAsync(s => s.SetProperty(t => t.RevokedAt, utcNow));
}
