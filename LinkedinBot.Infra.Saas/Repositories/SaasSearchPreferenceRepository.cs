using LinkedinBot.DTO.Models;
using LinkedinBot.Infra.Interfaces.AppServices;
using LinkedinBot.Infra.Saas.Data;
using Microsoft.EntityFrameworkCore;

namespace LinkedinBot.Infra.Saas.Repositories;

/// <summary>Search preferences of the current user (reads are filtered by the DbContext global query filter).</summary>
public class SaasSearchPreferenceRepository : ISearchPreferenceAppService
{
    private readonly SaasDbContext _context;
    private readonly ICurrentUserAccessor _currentUser;

    public SaasSearchPreferenceRepository(SaasDbContext context, ICurrentUserAccessor currentUser)
    {
        _context = context;
        _currentUser = currentUser;
    }

    public Task<List<SearchPreference>> ListAsync() =>
        _context.SearchPreferences.OrderBy(p => p.CreatedAt).ToListAsync();

    public Task<SearchPreference?> GetAsync(Guid id) =>
        _context.SearchPreferences.FirstOrDefaultAsync(p => p.Id == id);

    public Task<int> CountAsync() => _context.SearchPreferences.CountAsync();

    public async Task AddAsync(SearchPreference preference)
    {
        if (_currentUser.UserId == Guid.Empty)
            throw new InvalidOperationException("No current user: search preferences must belong to a user.");

        preference.UserId = _currentUser.UserId;
        _context.SearchPreferences.Add(preference);
        await _context.SaveChangesAsync();
    }

    public async Task UpdateAsync(SearchPreference preference)
    {
        // Only entities read through the tenant filter reach here; never let the owner change.
        if (preference.UserId != _currentUser.UserId)
            throw new InvalidOperationException("Search preference belongs to another user.");

        await _context.SaveChangesAsync();
    }

    public async Task DeleteAsync(SearchPreference preference)
    {
        if (preference.UserId != _currentUser.UserId)
            throw new InvalidOperationException("Search preference belongs to another user.");

        _context.SearchPreferences.Remove(preference);
        await _context.SaveChangesAsync();
    }
}
