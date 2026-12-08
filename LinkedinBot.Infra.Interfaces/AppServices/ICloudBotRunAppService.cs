using LinkedinBot.DTO.Models;

namespace LinkedinBot.Infra.Interfaces.AppServices;

/// <summary>
/// SaaS cloud bot: one bot cycle (search, AI analysis, apply) for one user's search, with that user's
/// LinkedIn session and resume. Throwing means the attempt failed (it will be retried).
/// </summary>
public interface ICloudBotRunAppService
{
    Task<CloudBotRunResult> RunAsync(SearchPreference search, CancellationToken cancellationToken);
}

/// <summary>Outcome of a run that did not fail. <see cref="SkipReason"/> set = nothing was done.</summary>
public record CloudBotRunResult(string? SkipReason = null)
{
    public static CloudBotRunResult Done { get; } = new();
    public static CloudBotRunResult Skip(string reason) => new(reason);
}
