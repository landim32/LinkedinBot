using LinkedinBot.Domain.Saas.Models;
using LinkedinBot.Domain.Saas.Repositories.Interfaces;

namespace LinkedinBot.Tests.Helpers;

/// <summary>Jobs of one user kept in memory, recording every transition (for the status flow tests).</summary>
public sealed class InMemoryUserJobRepository : IUserJobRepository
{
    private long _nextJobId = 1;
    private long _nextTransitionId = 1;

    public long UserId { get; init; } = 5;
    public List<UserJob> Jobs { get; } = [];
    public List<JobStatusTransition> Transitions { get; } = [];

    /// <summary>Makes the next writes throw (like a database failure).</summary>
    public Exception? FailWith { get; set; }

    public Task<UserJob?> GetByIdAsync(long userJobId) => Task.FromResult(Jobs.FirstOrDefault(j => j.UserJobId == userJobId));

    public Task<UserJob?> GetByUrlAsync(string jobUrl) => Task.FromResult(Jobs.FirstOrDefault(j => j.JobUrl == jobUrl));

    public Task InsertAsync(UserJob job, JobStatusTransition firstTransition)
    {
        ThrowIfFailing();
        job.UserId = UserId;
        job.UserJobId = _nextJobId++;
        Jobs.Add(job);
        Add(job, firstTransition);
        return Task.CompletedTask;
    }

    public Task UpdateAsync(UserJob job, JobStatusTransition? transition = null)
    {
        ThrowIfFailing();
        if (transition is not null)
            Add(job, transition);
        return Task.CompletedTask;
    }

    public Task<(List<UserJob> Items, int Total)> ListAsync(IReadOnlyCollection<JobStatus> statuses, long? searchPreferenceId, int skip, int take)
    {
        var query = Jobs.Where(j => statuses.Count == 0 || statuses.Contains(j.Status))
            .Where(j => searchPreferenceId is null || j.SearchPreferenceId == searchPreferenceId)
            .ToList();
        return Task.FromResult((query.Skip(skip).Take(take).ToList(), query.Count));
    }

    public Task<List<JobStatusTransition>> ListTransitionsAsync(long userJobId) =>
        Task.FromResult(Transitions.Where(t => t.UserJobId == userJobId).ToList());

    public List<JobStatus> StatusesOf(string jobUrl)
    {
        var job = Jobs.Single(j => j.JobUrl == jobUrl);
        return Transitions.Where(t => t.UserJobId == job.UserJobId).Select(t => t.ToStatus).ToList();
    }

    private void Add(UserJob job, JobStatusTransition transition)
    {
        transition.JobStatusTransitionId = _nextTransitionId++;
        transition.UserId = job.UserId;
        transition.UserJobId = job.UserJobId;
        Transitions.Add(transition);
    }

    private void ThrowIfFailing()
    {
        if (FailWith is not null)
            throw FailWith;
    }
}
