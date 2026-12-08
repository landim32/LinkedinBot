namespace LinkedinBot.Infra.Interfaces.AppServices;

/// <summary>SaaS cloud bot: puts a run in the job queue (Hangfire). Returns the queue's job id.</summary>
public interface IBotJobQueueAppService
{
    string Enqueue(Guid runId, Guid userId);
}
