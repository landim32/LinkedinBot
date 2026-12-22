using LinkedinBot.Domain.Saas.Models;
using LinkedinBot.Domain.Saas.Repositories.Interfaces;
using LinkedinBot.Infra.Saas.Data;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.ChangeTracking;

namespace LinkedinBot.Infra.Saas.Repositories;

/// <summary>
/// The current user's jobs and status transitions (filtered by the DbContext global query filter). Writes always set
/// the owner, never save without a user, and never leave a failed change pending in the context: the cloud cycle keeps
/// using the same context after an error on one job.
/// </summary>
public class SaasUserJobRepository : IUserJobRepository
{
    private readonly SaasDbContext _context;

    public SaasUserJobRepository(SaasDbContext context)
    {
        _context = context;
    }

    public Task<UserJob?> GetByIdAsync(long userJobId) =>
        _context.UserJobs.FirstOrDefaultAsync(j => j.UserJobId == userJobId);

    public Task<UserJob?> GetByUrlAsync(string jobUrl) =>
        _context.UserJobs.FirstOrDefaultAsync(j => j.JobUrl == jobUrl);

    public async Task InsertAsync(UserJob job, JobStatusTransition firstTransition)
    {
        var userId = RequireCurrentUser();
        job.UserId = userId;
        firstTransition.UserId = userId;

        // The transition needs the job's generated id: two statements in one transaction.
        await using var transaction = await _context.Database.BeginTransactionAsync();
        try
        {
            _context.UserJobs.Add(job);
            await _context.SaveChangesAsync();
            firstTransition.UserJobId = job.UserJobId;
            _context.JobStatusTransitions.Add(firstTransition);
            await _context.SaveChangesAsync();
            await transaction.CommitAsync();
        }
        catch
        {
            Detach(firstTransition);
            Detach(job);
            job.UserJobId = 0; // rolled back: a retry inserts it again
            firstTransition.UserJobId = 0;
            throw;
        }
    }

    public async Task UpdateAsync(UserJob job, JobStatusTransition? transition = null,
        IReadOnlyList<JobUnansweredQuestion>? questions = null)
    {
        if (job.UserId != RequireCurrentUser())
            throw new InvalidOperationException("A job can only be saved by its owner.");

        var entry = _context.Entry(job);
        var wasTracked = entry.State != EntityState.Detached;
        if (!wasTracked)
            _context.UserJobs.Update(job);

        if (transition is not null)
        {
            transition.UserId = job.UserId;
            transition.UserJobId = job.UserJobId;
            _context.JobStatusTransitions.Add(transition);
        }

        foreach (var question in questions ?? [])
        {
            question.UserId = job.UserId;
            question.UserJobId = job.UserJobId;
            _context.JobUnansweredQuestions.Add(question);
        }

        try
        {
            // One SaveChanges: the job, its transition and its questions are written in the same transaction.
            await _context.SaveChangesAsync();
        }
        catch
        {
            if (transition is not null)
                Detach(transition);
            foreach (var question in questions ?? [])
                Detach(question);
            Restore(entry, wasTracked);
            throw;
        }
    }

    public async Task<(List<UserJob> Items, int Total)> ListAsync(
        IReadOnlyCollection<JobStatus> statuses, long? searchPreferenceId, int skip, int take)
    {
        var query = _context.UserJobs.AsNoTracking();
        if (statuses.Count > 0)
        {
            var filter = statuses.ToArray();
            query = query.Where(j => filter.Contains(j.Status));
        }
        if (searchPreferenceId.HasValue)
            query = query.Where(j => j.SearchPreferenceId == searchPreferenceId);

        var total = await query.CountAsync();
        var items = await query
            .OrderByDescending(j => j.UpdatedAt).ThenByDescending(j => j.UserJobId)
            .Skip(skip).Take(take)
            .ToListAsync();
        return (items, total);
    }

    public Task<List<JobStatusTransition>> ListTransitionsAsync(long userJobId) =>
        _context.JobStatusTransitions.AsNoTracking()
            .Where(t => t.UserJobId == userJobId)
            .OrderBy(t => t.CreatedAt).ThenBy(t => t.JobStatusTransitionId)
            .ToListAsync();

    public Task<List<JobUnansweredQuestion>> ListUnansweredQuestionsAsync(long userJobId) =>
        _context.JobUnansweredQuestions.AsNoTracking()
            .Where(q => q.UserJobId == userJobId)
            .OrderBy(q => q.Position)
            .ToListAsync();

    private long RequireCurrentUser()
    {
        var userId = _context.CurrentUserId;
        if (userId <= 0)
            throw new InvalidOperationException("A job cannot be saved without a current user.");
        return userId;
    }

    /// <summary>Back to the last saved values (tracked job), or out of the context (job attached by this call).</summary>
    private static void Restore(EntityEntry<UserJob> entry, bool wasTracked)
    {
        if (!wasTracked)
        {
            entry.State = EntityState.Detached;
            return;
        }
        entry.CurrentValues.SetValues(entry.OriginalValues);
        entry.State = EntityState.Unchanged;
    }

    private void Detach(object entity)
    {
        var entry = _context.Entry(entity);
        if (entry.State != EntityState.Detached)
            entry.State = EntityState.Detached;
    }
}
