using LinkedinBot.DTO.Bot;
using LinkedinBot.DTO.Models;
using LinkedinBot.Infra.Interfaces.AppServices;
using LinkedinBot.Infra.Saas.Data;
using Microsoft.EntityFrameworkCore;

namespace LinkedinBot.Infra.Saas.Repositories;

/// <summary>
/// Cloud worker scheduling data of all users. Every query uses <c>IgnoreQueryFilters()</c> on purpose:
/// the worker has no current user. Registered only by the CloudWorker host.
/// </summary>
public class SaasBotQueueStoreRepository : IBotQueueStoreAppService
{
    private static readonly BotRunStatus[] ActiveStatuses = [BotRunStatus.Queued, BotRunStatus.Running, BotRunStatus.Retrying];

    private readonly SaasDbContext _context;

    public SaasBotQueueStoreRepository(SaasDbContext context)
    {
        _context = context;
    }

    public async Task<List<DueSearch>> ListDueAsync(DateTime utcNow, int take)
    {
        var paused = _context.BotStates.IgnoreQueryFilters().Where(s => s.Paused).Select(s => s.UserId);
        var busy = _context.BotRuns.IgnoreQueryFilters().Where(r => ActiveStatuses.Contains(r.Status)).Select(r => r.UserId);
        var withResume = _context.Resumes.IgnoreQueryFilters().Select(r => r.UserId);
        var withSession = _context.LinkedInSessions.IgnoreQueryFilters()
            .Where(s => s.EncryptedStorageState != null || (s.EncryptedEmail != null && s.EncryptedPassword != null))
            .Select(s => s.UserId);

        var candidates = await _context.SearchPreferences.IgnoreQueryFilters()
            .Where(p => p.Enabled && (p.NextRunAt == null || p.NextRunAt <= utcNow))
            .Where(p => !paused.Contains(p.UserId) && !busy.Contains(p.UserId))
            .Where(p => withResume.Contains(p.UserId) && withSession.Contains(p.UserId))
            .OrderBy(p => p.NextRunAt != null).ThenBy(p => p.NextRunAt).ThenBy(p => p.CreatedAt)
            .Select(p => new DueSearch(p.UserId, p.Id, p.SearchIntervalMinutes))
            .Take(take * 10)
            .ToListAsync();

        // One run per user at a time; the user's other due searches go in the next dispatches.
        return candidates.DistinctBy(c => c.UserId).Take(take).ToList();
    }

    public Task SetNextRunAsync(Guid searchPreferenceId, DateTime nextRunAt) =>
        _context.SearchPreferences.IgnoreQueryFilters()
            .Where(p => p.Id == searchPreferenceId)
            .ExecuteUpdateAsync(s => s.SetProperty(p => p.NextRunAt, nextRunAt));

    public Task<SearchPreference?> GetSearchAsync(Guid searchPreferenceId) =>
        _context.SearchPreferences.IgnoreQueryFilters().AsNoTracking().FirstOrDefaultAsync(p => p.Id == searchPreferenceId);

    public Task<bool> IsPausedAsync(Guid userId) =>
        _context.BotStates.IgnoreQueryFilters().AnyAsync(s => s.UserId == userId && s.Paused);

    public async Task AddRunAsync(BotRun run)
    {
        _context.BotRuns.Add(run);
        await _context.SaveChangesAsync();
    }

    public Task<BotRun?> GetRunAsync(Guid runId) =>
        _context.BotRuns.IgnoreQueryFilters().FirstOrDefaultAsync(r => r.Id == runId);

    public async Task UpdateRunAsync(BotRun run)
    {
        if (_context.Entry(run).State == EntityState.Detached)
            _context.BotRuns.Update(run);
        await _context.SaveChangesAsync();
    }
}
