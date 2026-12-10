using LinkedinBot.Domain.Saas.Models;
using LinkedinBot.Domain.Saas.Repositories.Interfaces;
using LinkedinBot.Infra.Saas.Data;
using Microsoft.EntityFrameworkCore;

namespace LinkedinBot.Infra.Saas.Repositories;

/// <summary>The current user's bot runs (filtered by the DbContext global query filter).</summary>
public class SaasBotRunRepository : IBotRunRepository
{
    private readonly SaasDbContext _context;

    public SaasBotRunRepository(SaasDbContext context)
    {
        _context = context;
    }

    public Task<List<BotRun>> ListRecentAsync(int take) =>
        _context.BotRuns.AsNoTracking()
            .OrderByDescending(r => r.QueuedAt).ThenByDescending(r => r.BotRunId)
            .Take(take)
            .ToListAsync();

    public Task<BotRun?> GetByIdAsync(long botRunId) =>
        _context.BotRuns.FirstOrDefaultAsync(r => r.BotRunId == botRunId);

    public async Task UpdateAsync(BotRun run)
    {
        // A tracked run saves only the columns that changed (e.g. never writes back a search id that a concurrent
        // search deletion has just cleared).
        if (_context.Entry(run).State == EntityState.Detached)
            _context.BotRuns.Update(run);
        await _context.SaveChangesAsync();
    }
}
