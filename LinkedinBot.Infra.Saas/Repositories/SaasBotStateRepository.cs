using System.Linq.Expressions;
using LinkedinBot.Domain.Saas.Models;
using LinkedinBot.Domain.Saas.Repositories.Interfaces;
using LinkedinBot.DTO.Exceptions;
using LinkedinBot.DTO.Models;
using LinkedinBot.Infra.Saas.Data;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Query;

namespace LinkedinBot.Infra.Saas.Repositories;

/// <summary>
/// The current user's bot switch: reads are filtered by the DbContext global query filter and inserts always set the
/// owner (never saved without a user).
/// </summary>
public class SaasBotStateRepository : IBotStateRepository
{
    public const string CONCURRENT_SAVE = "The bot was paused or resumed at the same time by another request. Try again.";

    private readonly SaasDbContext _context;

    public SaasBotStateRepository(SaasDbContext context)
    {
        _context = context;
    }

    public Task<BotState?> GetAsync() => _context.BotStates.FirstOrDefaultAsync();

    public async Task InsertAsync(BotState state)
    {
        var userId = _context.CurrentUserId;
        if (userId <= 0)
            throw new UnauthorizedException();
        state.UserId = userId;

        _context.BotStates.Add(state);
        try
        {
            await _context.SaveChangesAsync();
        }
        catch (DbUpdateException ex) when (SaasResumeRepository.IsUniqueViolation(ex))
        {
            // Two first pauses at the same time: the unique index on user_id decides.
            _context.Entry(state).State = EntityState.Detached;
            state.BotStateId = 0;
            throw new ConflictException(CONCURRENT_SAVE);
        }
    }

    public async Task UpdateAsync(BotState state)
    {
        // A tracked state saves only the columns that changed: a pause by the user never writes back over an access
        // loss recorded meanwhile.
        if (_context.Entry(state).State == EntityState.Detached)
            _context.BotStates.Update(state);
        await _context.SaveChangesAsync();
    }

    public async Task<bool> TryRecordAccessLostAsync(LinkedInSessionVersion version, LinkedInAccess reason, DateTime now) =>
        await ChangeForSessionAsync(version, now, state =>
        {
            RecordLoss(state, reason, now);
            return true;
        });

    public async Task<bool> RecordUnconfirmedAsync(LinkedInSessionVersion version, int maxRuns, DateTime now, DateTime retryAt) =>
        await ChangeForSessionAsync(version, now, state =>
        {
            if (state.AccessLostAt is not null)
                return false;
            if (++state.UnconfirmedRuns < maxRuns)
            {
                state.AccessRetryAt = retryAt;
                return false;
            }
            RecordLoss(state, LinkedInAccess.Unconfirmed, now);
            return true;
        });

    public Task ResetUnconfirmedAsync()
    {
        RequireUser();
        return ExecuteAsync(_context.BotStates.Where(s => s.UnconfirmedRuns > 0 || s.AccessRetryAt != null),
            s => s.SetProperty(e => e.UnconfirmedRuns, 0)
                .SetProperty(e => e.AccessRetryAt, (DateTime?)null));
    }

    public Task ClearAccessLostAsync(DateTime now)
    {
        RequireUser();
        return ExecuteAsync(
            _context.BotStates.Where(s => s.AccessLostAt != null || s.UnconfirmedRuns > 0 || s.AccessRetryAt != null),
            s => s.SetProperty(e => e.AccessLostAt, (DateTime?)null)
                .SetProperty(e => e.AccessLostReason, (LinkedInAccess?)null)
                .SetProperty(e => e.UnconfirmedRuns, 0)
                .SetProperty(e => e.AccessRetryAt, (DateTime?)null)
                .SetProperty(e => e.UpdatedAt, now));
    }

    private static void RecordLoss(BotState state, LinkedInAccess reason, DateTime now)
    {
        state.UnconfirmedRuns = 0;
        state.AccessRetryAt = null;
        if (state.AccessLostAt is not null)
            return;

        state.AccessLostAt = now;
        state.AccessLostReason = reason;
    }

    /// <summary>
    /// Applies <paramref name="change"/> to the user's row in a transaction that first locks the session row at
    /// <paramref name="version"/> (an update that changes nothing). A reconnection made at the same time either changed
    /// the version already (nothing is written) or waits for this transaction and clears the result afterwards.
    /// </summary>
    private async Task<bool> ChangeForSessionAsync(LinkedInSessionVersion version, DateTime now, Func<BotState, bool> change)
    {
        var userId = RequireUser();
        for (var attempt = 1; ; attempt++)
        {
            await using var transaction = await _context.Database.BeginTransactionAsync();
            var locked = await _context.LinkedInSessions
                .Where(s => s.LinkedInSessionId == version.LinkedInSessionId && s.UpdatedAt == version.UpdatedAt)
                .ExecuteUpdateAsync(s => s.SetProperty(e => e.UpdatedAt, e => e.UpdatedAt));
            if (locked == 0)
                return false;

            DetachStates();
            var state = await _context.BotStates.FirstOrDefaultAsync();
            if (state is null)
            {
                state = new BotState { UserId = userId, UpdatedAt = now };
                _context.BotStates.Add(state);
            }

            var result = change(state);
            state.UpdatedAt = now;
            try
            {
                await _context.SaveChangesAsync();
                await transaction.CommitAsync();
                return result;
            }
            catch (DbUpdateException ex) when (attempt == 1 && SaasResumeRepository.IsUniqueViolation(ex))
            {
                // The row was created at the same time (the user's first pause): do it again over it.
                DetachStates();
            }
            catch
            {
                // Left in the shared context, the next save would write it without the session check.
                DetachStates();
                throw;
            }
        }
    }

    /// <summary>One statement over the current user's row; the tracked copy would be stale afterwards.</summary>
    private async Task<int> ExecuteAsync(IQueryable<BotState> states,
        Expression<Func<SetPropertyCalls<BotState>, SetPropertyCalls<BotState>>> set)
    {
        var changed = await states.ExecuteUpdateAsync(set);
        DetachStates();
        return changed;
    }

    private void DetachStates()
    {
        foreach (var entry in _context.ChangeTracker.Entries<BotState>().ToList())
            entry.State = EntityState.Detached;
    }

    private long RequireUser()
    {
        var userId = _context.CurrentUserId;
        if (userId <= 0)
            throw new UnauthorizedException();
        return userId;
    }
}
