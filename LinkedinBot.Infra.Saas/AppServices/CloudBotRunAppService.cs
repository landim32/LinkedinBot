using LinkedinBot.Infra.Interfaces.AppServices;

namespace LinkedinBot.Infra.Saas.AppServices;

/// <summary>
/// Placeholder of the cloud bot cycle: the queue (issue #9) runs end to end, but nothing is searched or applied until
/// the isolated browser per user (issue #10) replaces this class.
/// </summary>
public class CloudBotRunAppService : ICloudBotRunAppService
{
    public const string NOT_AVAILABLE = "The cloud bot browser cycle is not available yet.";

    public Task<CloudBotRunResult> RunAsync(long searchPreferenceId, CancellationToken cancellationToken) =>
        Task.FromResult(CloudBotRunResult.Skip(NOT_AVAILABLE));
}
