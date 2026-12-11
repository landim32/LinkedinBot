using System.Data;
using LinkedinBot.Domain.Saas.Models;
using LinkedinBot.Domain.Saas.Repositories.Interfaces;
using LinkedinBot.DTO.Exceptions;
using LinkedinBot.Infra.Saas.Data;
using Microsoft.EntityFrameworkCore;
using Npgsql;

namespace LinkedinBot.Infra.Saas.Repositories;

/// <summary>
/// Search preferences of the current user: reads are filtered by the DbContext global query filter and inserts
/// always set the owner (never saved without a user).
/// </summary>
public class SaasSearchPreferenceRepository : ISearchPreferenceRepository
{
    public const string CONCURRENT_CHANGE = "The search preferences were changed at the same time. Try again.";

    /// <summary>Attempts of the limit check + insert when PostgreSQL aborts it for a concurrent insert.</summary>
    internal const int MAX_INSERT_ATTEMPTS = 3;

    private readonly SaasDbContext _context;

    public SaasSearchPreferenceRepository(SaasDbContext context)
    {
        _context = context;
    }

    public Task<List<SearchPreference>> ListAsync() =>
        _context.SearchPreferences.AsNoTracking()
            .OrderBy(p => p.CreatedAt).ThenBy(p => p.SearchPreferenceId)
            .ToListAsync();

    public Task<SearchPreference?> GetByIdAsync(long searchPreferenceId) =>
        _context.SearchPreferences.FirstOrDefaultAsync(p => p.SearchPreferenceId == searchPreferenceId);

    public async Task<bool> InsertWithinLimitAsync(SearchPreference preference, int maxPerUser)
    {
        var userId = _context.CurrentUserId;
        if (userId <= 0)
            throw new UnauthorizedException();
        preference.UserId = userId;

        for (var attempt = 1; ; attempt++)
        {
            // Serializable: two concurrent requests that both count 9 cannot both insert; PostgreSQL aborts one
            // of them with a serialization failure, which is retried (and then sees the other's row).
            await using var transaction = await _context.Database.BeginTransactionAsync(IsolationLevel.Serializable);
            try
            {
                if (await _context.SearchPreferences.CountAsync() >= maxPerUser)
                    return false;

                _context.SearchPreferences.Add(preference);
                await _context.SaveChangesAsync();
                await transaction.CommitAsync();
                return true;
            }
            catch (Exception ex) when (IsSerializationFailure(ex))
            {
                await transaction.RollbackAsync();
                _context.Entry(preference).State = EntityState.Detached;
                preference.SearchPreferenceId = 0;

                if (attempt >= MAX_INSERT_ATTEMPTS)
                    throw new ConflictException(CONCURRENT_CHANGE);
            }
        }
    }

    public async Task UpdateAsync(SearchPreference preference)
    {
        _context.SearchPreferences.Update(preference);
        await _context.SaveChangesAsync();
    }

    public async Task DeleteAsync(SearchPreference preference)
    {
        // The search's bot runs and jobs stay as history (no Cascade): unlink them first, in the same transaction.
        await using var transaction = await _context.Database.BeginTransactionAsync();
        await _context.BotRuns
            .Where(r => r.SearchPreferenceId == preference.SearchPreferenceId)
            .ExecuteUpdateAsync(s => s.SetProperty(r => r.SearchPreferenceId, (long?)null));
        await _context.UserJobs
            .Where(j => j.SearchPreferenceId == preference.SearchPreferenceId)
            .ExecuteUpdateAsync(s => s.SetProperty(j => j.SearchPreferenceId, (long?)null));
        _context.SearchPreferences.Remove(preference);
        await _context.SaveChangesAsync();
        await transaction.CommitAsync();
    }

    internal static bool IsSerializationFailure(Exception ex) =>
        (ex as PostgresException ?? ex.InnerException as PostgresException)?.SqlState == PostgresErrorCodes.SerializationFailure;
}
