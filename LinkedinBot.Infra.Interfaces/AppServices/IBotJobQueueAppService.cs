namespace LinkedinBot.Infra.Interfaces.AppServices;

/// <summary>SaaS cloud bot: puts a run in the job queue (Hangfire). The job carries the run's user.</summary>
public interface IBotJobQueueAppService
{
    /// <summary>Returns the queue's job id.</summary>
    string Enqueue(long botRunId, long userId);
}
