using LinkedinBot.DTO.Models;
using LinkedinBot.Infra.Interfaces.AppServices;
using LinkedinBot.Infra.Saas.Data;
using Microsoft.EntityFrameworkCore;

namespace LinkedinBot.Infra.Saas.Repositories;

/// <summary>Resume of the current user (reads are filtered by the DbContext global query filter).</summary>
public class SaasResumeRepository : IResumeAppService
{
    private readonly SaasDbContext _context;
    private readonly ICurrentUserAccessor _currentUser;

    public SaasResumeRepository(SaasDbContext context, ICurrentUserAccessor currentUser)
    {
        _context = context;
        _currentUser = currentUser;
    }

    public Task<UserResume?> GetAsync() => _context.Resumes.FirstOrDefaultAsync();

    public async Task AddAsync(UserResume resume)
    {
        if (_currentUser.UserId == Guid.Empty)
            throw new InvalidOperationException("No current user: a resume must belong to a user.");

        resume.UserId = _currentUser.UserId;
        _context.Resumes.Add(resume);
        await _context.SaveChangesAsync();
    }

    public async Task UpdateAsync(UserResume resume)
    {
        EnsureOwner(resume);
        await _context.SaveChangesAsync();
    }

    public async Task DeleteAsync(UserResume resume)
    {
        EnsureOwner(resume);
        _context.Resumes.Remove(resume);
        await _context.SaveChangesAsync();
    }

    private void EnsureOwner(UserResume resume)
    {
        if (resume.UserId != _currentUser.UserId)
            throw new InvalidOperationException("Resume belongs to another user.");
    }
}
