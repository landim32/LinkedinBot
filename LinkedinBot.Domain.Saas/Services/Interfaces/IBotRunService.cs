namespace LinkedinBot.Domain.Saas.Services.Interfaces;

/// <summary>
/// CloudWorker: executes one queued run and records its status (retry / dead-letter). Called inside a job scope whose
/// current user is the run's user, so every read is filtered by that user.
/// </summary>
public interface IBotRunService
{
    /// <param name="attempt">1 on the first execution, 2 on the first retry, ...</param>
    /// <exception cref="Exception">Rethrows the failure so the queue retries it (or keeps it as failed after the last attempt).</exception>
    Task ExecuteAsync(long botRunId, int attempt, CancellationToken cancellationToken);

    /// <summary>
    /// Records an attempt that failed before the run could start (e.g. the user's lock was not acquired): Retrying, or
    /// DeadLetter on the last attempt, so the run never stays active forever.
    /// </summary>
    Task RecordFailedAttemptAsync(long botRunId, int attempt);
}
