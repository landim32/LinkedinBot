namespace LinkedinBot.Domain.Saas.Services.Interfaces;

/// <summary>CloudWorker: queues a run for every search that is due (called once a minute, outside any user).</summary>
public interface IBotDispatchService
{
    /// <summary>Returns how many runs were queued.</summary>
    Task<int> DispatchDueAsync(CancellationToken cancellationToken = default);
}
