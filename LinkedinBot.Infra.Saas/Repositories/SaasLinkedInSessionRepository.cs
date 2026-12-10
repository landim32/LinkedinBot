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

    public async Task DeleteAsync(LinkedInSession session)
    {
        _context.LinkedInSessions.Remove(session);
        await _context.SaveChangesAsync();
    }
}
