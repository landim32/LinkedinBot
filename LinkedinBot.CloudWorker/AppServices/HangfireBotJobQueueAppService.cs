using Hangfire;
using LinkedinBot.CloudWorker.Jobs;
using LinkedinBot.Infra.Interfaces.AppServices;

namespace LinkedinBot.CloudWorker.AppServices;

public class HangfireBotJobQueueAppService : IBotJobQueueAppService
{
    private readonly IBackgroundJobClient _jobs;

    public HangfireBotJobQueueAppService(IBackgroundJobClient jobs)
    {
        _jobs = jobs;
    }

    public string Enqueue(Guid runId, Guid userId) =>
        _jobs.Enqueue<BotRunJob>(BotRunJob.Queue, job => job.RunAsync(runId, userId, null, CancellationToken.None));
}
