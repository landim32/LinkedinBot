using LinkedinBot.Domain.Saas.Models;
using LinkedinBot.Domain.Saas.Repositories.Interfaces;

namespace LinkedinBot.Tests.Helpers;

/// <summary>Jobs of one user kept in memory, recording every transition (for the status flow tests).</summary>
public sealed class InMemoryUserJobRepository : IUserJobRepository
{
    private long _nextJobId = 1;
    private long _nextTransitionId = 1;
    private readonly Dictionary<long, Saved> _saved = [];

    public long UserId { get; init; } = 5;
    public List<UserJob> Jobs { get; } = [];
    public List<JobStatusTransition> Transitions { get; } = [];
    public List<JobUnansweredQuestion> Questions { get; } = [];

    /// <summary>Makes the next writes throw (like a database failure).</summary>
    public Exception? FailWith { get; set; }

    /// <summary>Makes only the next N writes throw (a short database failure).</summary>
    public int FailTimes { get; set; }

    /// <summary>Calls to <see cref="UpdateAsync"/>, failed ones included.</summary>
    public int UpdateCalls { get; private set; }

    public Task<UserJob?> GetByIdAsync(long userJobId) => Task.FromResult(Jobs.FirstOrDefault(j => j.UserJobId == userJobId));

    public Task<UserJob?> GetByUrlAsync(string jobUrl) => Task.FromResult(Jobs.FirstOrDefault(j => j.JobUrl == jobUrl));

    public Task InsertAsync(UserJob job, JobStatusTransition firstTransition)
    {
        ThrowIfFailing();
        job.UserId = UserId;
        job.UserJobId = _nextJobId++;
        Jobs.Add(job);
        Add(job, firstTransition);
        _saved[job.UserJobId] = Saved.From(job);
        return Task.CompletedTask;
    }

    public Task UpdateAsync(UserJob job, JobStatusTransition? transition = null,
        IReadOnlyList<JobUnansweredQuestion>? questions = null)
    {
        UpdateCalls++;
        try
        {
            ThrowIfFailing();
        }
        catch
        {
            // Like SaasUserJobRepository: a failed save restores the job to its last saved values.
            if (_saved.TryGetValue(job.UserJobId, out var saved))
                saved.RestoreTo(job);
            throw;
        }

        if (transition is not null)
            Add(job, transition);
        foreach (var question in questions ?? [])
        {
            question.UserId = job.UserId;
            question.UserJobId = job.UserJobId;
            Questions.Add(question);
        }
        _saved[job.UserJobId] = Saved.From(job);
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

    public Task<List<JobUnansweredQuestion>> ListUnansweredQuestionsAsync(long userJobId) =>
        Task.FromResult(Questions.Where(q => q.UserJobId == userJobId).OrderBy(q => q.Position).ToList());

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
        if (FailTimes > 0)
        {
            FailTimes--;
            throw new InvalidOperationException("Simulated database failure.");
        }
    }

    private sealed record Saved(JobStatus Status, string? Reason, DateTime UpdatedAt, DateTime? AppliedAt,
        int ProcessingAttempts, bool ShouldApply, double? ConfidenceScore, DateTime? AnalyzedAt,
        PendingReasonCode? PendingReasonCode, int? PendingStep, bool DiscardUnconfirmed, string? ExternalApplyUrl)
    {
        public static Saved From(UserJob job) => new(job.Status, job.Reason, job.UpdatedAt, job.AppliedAt,
            job.ProcessingAttempts, job.ShouldApply, job.ConfidenceScore, job.AnalyzedAt,
            job.PendingReasonCode, job.PendingStep, job.DiscardUnconfirmed,
            job.ExternalApplyUrl);

        public void RestoreTo(UserJob job)
        {
            job.Status = Status;
            job.Reason = Reason;
            job.UpdatedAt = UpdatedAt;
            job.AppliedAt = AppliedAt;
            job.ProcessingAttempts = ProcessingAttempts;
            job.ShouldApply = ShouldApply;
            job.ConfidenceScore = ConfidenceScore;
            job.AnalyzedAt = AnalyzedAt;
            job.PendingReasonCode = PendingReasonCode;
            job.PendingStep = PendingStep;
            job.DiscardUnconfirmed = DiscardUnconfirmed;
            job.ExternalApplyUrl = ExternalApplyUrl;
        }
    }
}
