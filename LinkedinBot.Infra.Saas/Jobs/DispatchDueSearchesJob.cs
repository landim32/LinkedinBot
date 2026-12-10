using Hangfire;
using LinkedinBot.Domain.Saas.Services.Interfaces;

namespace LinkedinBot.Infra.Saas.Jobs;

/// <summary>Recurring Hangfire job (every minute): queues a run for every search that is due.</summary>
public class DispatchDueSearchesJob
{
    public const string RECURRING_JOB_ID = "bot-dispatcher";

    private readonly IBotDispatchService _dispatch;

    public DispatchDueSearchesJob(IBotDispatchService dispatch)
    {
        _dispatch = dispatch;
    }

    // Only one dispatcher at a time across all CloudWorker instances; a failed dispatch is not retried (the next
    // minute dispatches again) and is not kept as a failed job.
    [DisableConcurrentExecution(timeoutInSeconds: 50)]
    [AutomaticRetry(Attempts = 0, OnAttemptsExceeded = AttemptsExceededAction.Delete)]
    public Task RunAsync(CancellationToken cancellationToken) => _dispatch.DispatchDueAsync(cancellationToken);
}
