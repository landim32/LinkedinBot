using LinkedinBot.Domain.Saas.Models;
using LinkedinBot.Domain.Saas.Repositories.Interfaces;
using LinkedinBot.DTO.Exceptions;
using LinkedinBot.Infra.Saas.Data;
using Microsoft.EntityFrameworkCore;

namespace LinkedinBot.Infra.Saas.Repositories;

/// <summary>
/// LinkedIn session of the current user: reads are filtered by the DbContext global query filter and inserts always
/// set the owner (never saved without a user). Only ciphertext reaches this repository.
/// </summary>
public class SaasLinkedInSessionRepository : ILinkedInSessionRepository
{
    public const string CONCURRENT_SAVE = "The LinkedIn session was saved at the same time by another request. Try again.";

    private readonly SaasDbContext _context;

    public SaasLinkedInSessionRepository(SaasDbContext context)
    {
        _context = context;
    }

    public Task<LinkedInSession?> GetAsync() => _context.LinkedInSessions.FirstOrDefaultAsync();

    public async Task InsertAsync(LinkedInSession session)
    {
        var userId = _context.CurrentUserId;
        if (userId <= 0)
            throw new UnauthorizedException();
        session.UserId = userId;

        _context.LinkedInSessions.Add(session);
        try
        {
            await _context.SaveChangesAsync();
        }
        catch (DbUpdateException ex) when (SaasResumeRepository.IsUniqueViolation(ex))
        {
            // Two first saves at the same time: the unique index on user_id decides.
            _context.Entry(session).State = EntityState.Detached;
            session.LinkedInSessionId = 0;
            throw new ConflictException(CONCURRENT_SAVE);
        }
    }

    public async Task UpdateAsync(LinkedInSession session)
    {
        _context.LinkedInSessions.Update(session);
        await _context.SaveChangesAsync();
    }

    public async Task<bool> TryUpdateStorageStateAsync(
        LinkedInSessionVersion version, string encryptedStorageState, DateTime? expiresAt, int cookieCount)
    {
        if (_context.CurrentUserId <= 0)
            throw new UnauthorizedException();

        // One statement: the database checks the version and writes in the same step, so a change the user makes at
        // the same time is never overwritten. The query filter keeps it to the current user's row. Not GetAsync() +
        // UpdateAsync(): the tracked entity holds the values read at the start of the run, so comparing against it
        // would always pass and the update would write every column, bringing back credentials the user removed.
        // A parameter, not DateTime.UtcNow inside the expression: Npgsql translates that to a "timestamp with time zone"
        // function, which it refuses to assign to this "timestamp without time zone" column.
        var now = DateTime.UtcNow;
        var changed = await _context.LinkedInSessions
            .Where(s => s.LinkedInSessionId == version.LinkedInSessionId && s.UpdatedAt == version.UpdatedAt)
            .ExecuteUpdateAsync(s => s
                .SetProperty(e => e.EncryptedStorageState, encryptedStorageState)
                .SetProperty(e => e.StorageStateExpiresAt, expiresAt)
                .SetProperty(e => e.CookieCount, cookieCount)
                .SetProperty(e => e.UpdatedAt, now));
        return changed == 1;
    }

    public async Task DeleteAsync(LinkedInSession session)
    {
        _context.LinkedInSessions.Remove(session);
        await _context.SaveChangesAsync();
    }
}
