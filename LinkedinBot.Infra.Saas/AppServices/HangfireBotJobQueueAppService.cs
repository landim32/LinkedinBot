using Hangfire;
using LinkedinBot.Infra.Interfaces.AppServices;
using LinkedinBot.Infra.Saas.Jobs;

namespace LinkedinBot.Infra.Saas.AppServices;

/// <summary>Queues a bot run as a <see cref="BotRunJob"/> (queue "bot"); the job carries the run's user.</summary>
public class HangfireBotJobQueueAppService : IBotJobQueueAppService
{
    private readonly IBackgroundJobClient _jobs;

    public HangfireBotJobQueueAppService(IBackgroundJobClient jobs)
    {
        _jobs = jobs;
    }

    public string Enqueue(long botRunId, long userId) =>
        _jobs.Enqueue<BotRunJob>(job => job.RunAsync(botRunId, userId, null, CancellationToken.None));
}
