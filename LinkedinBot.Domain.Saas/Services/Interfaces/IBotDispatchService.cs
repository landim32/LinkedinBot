namespace LinkedinBot.Domain.Saas.Services.Interfaces;

/// <summary>Cloud worker: queues a run for every search that is due (called once a minute).</summary>
public interface IBotDispatchService
{
    /// <summary>Returns how many runs were queued.</summary>
    Task<int> DispatchDueAsync(CancellationToken cancellationToken = default);
}
