using LinkedinBot.DTO.Models;
using LinkedinBot.Infra.Interfaces.AppServices;
using LinkedinBot.Infra.Saas.Data;
using Microsoft.EntityFrameworkCore;

namespace LinkedinBot.Infra.Saas.Repositories;

/// <summary>The current user's tracked jobs and transitions (tenant-filtered).</summary>
public class SaasUserJobRepository : IUserJobAppService
{
    private readonly SaasDbContext _context;
    private readonly ICurrentUserAccessor _currentUser;

    public SaasUserJobRepository(SaasDbContext context, ICurrentUserAccessor currentUser)
    {
        _context = context;
        _currentUser = currentUser;
    }

    public Task<UserJob?> GetAsync(int id) => _context.JobHistory.FirstOrDefaultAsync(j => j.Id == id);

    public Task<UserJob?> GetByUrlAsync(string jobUrl) => _context.JobHistory.FirstOrDefaultAsync(j => j.JobUrl == jobUrl);

    public async Task AddAsync(UserJob job, JobStatusTransition firstTransition)
    {
        var userId = RequireUser();
        job.UserId = userId;
        await using var tx = await BeginAsync();
        _context.JobHistory.Add(job);
        await _context.SaveChangesAsync();

        firstTransition.JobId = job.Id;
        firstTransition.UserId = userId;
        _context.JobStatusTransitions.Add(firstTransition);
        await _context.SaveChangesAsync();
        if (tx is not null)
            await tx.CommitAsync();
    }

    public async Task UpdateAsync(UserJob job, JobStatusTransition transition)
    {
        var userId = RequireUser();
        // Only jobs read through the tenant filter reach here; never let the owner change.
        if (job.UserId != userId)
            throw new InvalidOperationException("The job belongs to another user.");

        transition.JobId = job.Id;
        transition.UserId = userId;
        _context.JobStatusTransitions.Add(transition);
        await _context.SaveChangesAsync(); // one SaveChanges = one transaction
    }

    public async Task<(List<UserJob> Items, int Total)> ListAsync(
        IReadOnlyCollection<JobStatus>? statuses, Guid? searchPreferenceId, int skip, int take)
    {
        var query = _context.JobHistory.AsNoTracking();
        if (statuses is { Count: > 0 })
            query = query.Where(j => statuses.Contains(j.JobStatus));
        if (searchPreferenceId is { } searchId)
            query = query.Where(j => j.SearchPreferenceId == searchId);

        var total = await query.CountAsync();
        var items = await query.OrderByDescending(j => j.UpdatedAt).ThenByDescending(j => j.Id)
            .Skip(skip).Take(take).ToListAsync();
        return (items, total);
    }

    public Task<List<JobStatusTransition>> ListTransitionsAsync(int jobId) =>
        _context.JobStatusTransitions.AsNoTracking().Where(t => t.JobId == jobId).OrderBy(t => t.At).ThenBy(t => t.Id).ToListAsync();

    private Guid RequireUser() =>
        _currentUser.UserId == Guid.Empty
            ? throw new InvalidOperationException("No current user: SaaS jobs must belong to a user.")
            : _currentUser.UserId;

    // Providers without transactions (e.g. in-memory) just skip it.
    private async Task<Microsoft.EntityFrameworkCore.Storage.IDbContextTransaction?> BeginAsync() =>
        _context.Database.IsRelational() && _context.Database.CurrentTransaction is null
            ? await _context.Database.BeginTransactionAsync()
            : null;
}
