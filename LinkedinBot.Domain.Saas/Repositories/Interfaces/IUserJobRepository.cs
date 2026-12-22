using LinkedinBot.Domain.Saas.Models;

namespace LinkedinBot.Domain.Saas.Repositories.Interfaces;

/// <summary>
/// The current user's tracked jobs and their status transitions (global query filter): read by the panel, and
/// written by the cloud bot once the run's user is set.
/// </summary>
public interface IUserJobRepository
{
    /// <summary>Null when it does not exist or belongs to another user.</summary>
    Task<UserJob?> GetByIdAsync(long userJobId);

    /// <summary>The job tracked for this URL, if any.</summary>
    Task<UserJob?> GetByUrlAsync(string jobUrl);

    /// <summary>
    /// Adds the job (owned by the current user) with its first transition, atomically. If saving fails nothing stays
    /// pending in the unit of work.
    /// </summary>
    Task InsertAsync(UserJob job, JobStatusTransition firstTransition);

    /// <summary>
    /// Saves the changes of a job read through this repository and, when given, the transition and its unanswered
    /// questions, atomically. If saving
    /// fails the job is restored to its last saved values and nothing stays pending in the unit of work.
    /// </summary>
    Task UpdateAsync(UserJob job, JobStatusTransition? transition = null,
        IReadOnlyList<JobUnansweredQuestion>? questions = null);

    /// <summary>In the form's order.</summary>
    Task<List<JobUnansweredQuestion>> ListUnansweredQuestionsAsync(long userJobId);

    /// <summary>Most recently updated first. Empty <paramref name="statuses"/> / null search = all.</summary>
    Task<(List<UserJob> Items, int Total)> ListAsync(
        IReadOnlyCollection<JobStatus> statuses, long? searchPreferenceId, int skip, int take);

    /// <summary>Oldest first.</summary>
    Task<List<JobStatusTransition>> ListTransitionsAsync(long userJobId);
}
