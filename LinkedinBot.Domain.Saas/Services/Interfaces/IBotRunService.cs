namespace LinkedinBot.Domain.Saas.Services.Interfaces;

/// <summary>Cloud worker: executes one queued run and records its status (retry / dead-letter).</summary>
public interface IBotRunService
{
    /// <param name="attempt">1 on the first execution, 2 on the first retry, ...</param>
    /// <exception cref="Exception">Rethrows the failure so the queue retries it (or keeps it as failed after the last attempt).</exception>
    Task ExecuteAsync(Guid runId, int attempt, CancellationToken cancellationToken);
}
