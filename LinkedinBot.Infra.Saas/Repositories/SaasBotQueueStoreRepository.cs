using LinkedinBot.Domain.Saas.Models;
using LinkedinBot.Domain.Saas.Repositories.Interfaces;
using LinkedinBot.Infra.Saas.Data;
using Microsoft.EntityFrameworkCore;

namespace LinkedinBot.Infra.Saas.Repositories;

/// <summary>
/// Scheduling data of all users, for the CloudWorker dispatcher only. Every query uses <c>IgnoreQueryFilters()</c> on
/// purpose: the dispatcher has no current user. This is the only repository allowed to do that (constitution); it is
/// registered only by <c>RegisterCloudBot()</c> and never reaches the API.
/// </summary>
public class SaasBotQueueStoreRepository : IBotQueueStoreAppService
{
    /// <summary>Candidates read per due user, so users with several due searches do not crowd out the others.</summary>
    internal const int CANDIDATES_PER_SLOT = 10;

    private readonly SaasDbContext _context;

    public SaasBotQueueStoreRepository(SaasDbContext context)
    {
        _context = context;
    }

    public async Task<List<DueSearch>> ListDueAsync(DateTime utcNow, int take)
    {
        // Paused by the user, stopped by a lost LinkedIn access or waiting after an unconfirmed one.
        var paused = _context.BotStates.IgnoreQueryFilters()
            .Where(s => s.Paused || s.AccessLostAt != null || s.AccessRetryAt > utcNow)
            .Select(s => s.UserId);
        var busy = _context.BotRuns.IgnoreQueryFilters()
            .Where(r => BotRun.ActiveStatuses.Contains(r.Status))
            .Select(r => r.UserId);
        var withResume = _context.Resumes.IgnoreQueryFilters().Select(r => r.UserId);
        var withSession = _context.LinkedInSessions.IgnoreQueryFilters()
            .Where(s => s.EncryptedStorageState != null || (s.EncryptedEmail != null && s.EncryptedPassword != null))
            .Select(s => s.UserId);

        var candidates = await _context.SearchPreferences.IgnoreQueryFilters()
            .Where(p => p.Enabled && (p.NextRunAt == null || p.NextRunAt <= utcNow))
            .Where(p => !paused.Contains(p.UserId) && !busy.Contains(p.UserId))
            .Where(p => withResume.Contains(p.UserId) && withSession.Contains(p.UserId))
            .OrderBy(p => p.NextRunAt != null).ThenBy(p => p.NextRunAt).ThenBy(p => p.SearchPreferenceId)
            .Select(p => new DueSearch(p.UserId, p.SearchPreferenceId, p.SearchIntervalMinutes))
            .Take(take * CANDIDATES_PER_SLOT)
            .ToListAsync();

        // One run per user at a time; the user's other due searches go in the next dispatches.
        return candidates.DistinctBy(c => c.UserId).Take(take).ToList();
    }

    public async Task<bool> TryAddRunAsync(BotRun run)
    {
        _context.BotRuns.Add(run);
        try
        {
            await _context.SaveChangesAsync();
            return true;
        }
        catch (DbUpdateException ex) when (SaasResumeRepository.IsUniqueViolation(ex))
        {
            // The partial unique index: the user already has an active run.
            Detach(run);
            run.BotRunId = 0;
            return false;
        }
        catch
        {
            // Any other failure (a search deleted since ListDueAsync breaks the foreign key, a cancellation, the
            // database going away): the caller skips this search, so the run must not stay Added in the context shared
            // by the whole dispatch, or every SaveChangesAsync after this one would try to insert it again and fail.
            Detach(run);
            run.BotRunId = 0;
            throw;
        }
    }

    public async Task UpdateRunAsync(BotRun run)
    {
        // A tracked run saves only the columns that changed (e.g. never writes back a search id that a concurrent
        // search deletion has just cleared).
        if (_context.Entry(run).State == EntityState.Detached)
            _context.BotRuns.Update(run);
        await _context.SaveChangesAsync();
    }

    public async Task DeleteRunAsync(BotRun run)
    {
        _context.BotRuns.Remove(run);
        try
        {
            await _context.SaveChangesAsync();
        }
        catch
        {
            // Same as TryAddRunAsync: a run left Deleted in the shared context would make every later save fail.
            Detach(run);
            throw;
        }
    }

    private void Detach(BotRun run) => _context.Entry(run).State = EntityState.Detached;

    public Task SetNextRunAsync(long searchPreferenceId, DateTime nextRunAt) =>
        _context.SearchPreferences.IgnoreQueryFilters()
            .Where(p => p.SearchPreferenceId == searchPreferenceId)
            .ExecuteUpdateAsync(s => s.SetProperty(p => p.NextRunAt, nextRunAt));

    public Task<int> AbandonStaleRunsAsync(DateTime queuedBefore, DateTime utcNow) =>
        _context.BotRuns.IgnoreQueryFilters()
            .Where(r => BotRun.ActiveStatuses.Contains(r.Status) && r.QueuedAt < queuedBefore)
            .ExecuteUpdateAsync(s => s
                .SetProperty(r => r.Status, BotRunStatus.DeadLetter)
                .SetProperty(r => r.Reason, BotRun.REASON_ABANDONED)
                .SetProperty(r => r.FinishedAt, utcNow));
}
