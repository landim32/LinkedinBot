using LinkedinBot.Domain.Saas.Models;
using LinkedinBot.Domain.Saas.Repositories.Interfaces;
using LinkedinBot.DTO.Exceptions;
using LinkedinBot.Infra.Saas.Data;
using Microsoft.EntityFrameworkCore;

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
        _context.BotStates.Update(state);
        await _context.SaveChangesAsync();
    }
}
