using LinkedinBot.DTO.Models;
using LinkedinBot.Infra.Interfaces.AppServices;
using LinkedinBot.Infra.Saas.Data;
using Microsoft.EntityFrameworkCore;

namespace LinkedinBot.Infra.Saas.Repositories;

/// <summary>The current user's bot runs (tenant-filtered, read-only).</summary>
public class SaasBotRunRepository : IBotRunAppService
{
    private readonly SaasDbContext _context;

    public SaasBotRunRepository(SaasDbContext context)
    {
        _context = context;
    }

    public Task<List<BotRun>> ListRecentAsync(int take) =>
        _context.BotRuns.AsNoTracking().OrderByDescending(r => r.QueuedAt).Take(take).ToListAsync();
}
