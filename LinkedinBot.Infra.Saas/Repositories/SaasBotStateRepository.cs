using LinkedinBot.DTO.Models;
using LinkedinBot.Infra.Interfaces.AppServices;
using LinkedinBot.Infra.Saas.Data;
using Microsoft.EntityFrameworkCore;

namespace LinkedinBot.Infra.Saas.Repositories;

/// <summary>The current user's bot switch (tenant-filtered).</summary>
public class SaasBotStateRepository : IBotStateAppService
{
    private readonly SaasDbContext _context;
    private readonly ICurrentUserAccessor _currentUser;

    public SaasBotStateRepository(SaasDbContext context, ICurrentUserAccessor currentUser)
    {
        _context = context;
        _currentUser = currentUser;
    }

    public Task<BotState?> GetAsync() => _context.BotStates.FirstOrDefaultAsync();

    public async Task SaveAsync(BotState state)
    {
        if (_currentUser.UserId == Guid.Empty || state.UserId != _currentUser.UserId)
            throw new InvalidOperationException("The bot state must belong to the current user.");

        if (_context.Entry(state).State == EntityState.Detached)
            _context.BotStates.Add(state);
        await _context.SaveChangesAsync();
    }
}
