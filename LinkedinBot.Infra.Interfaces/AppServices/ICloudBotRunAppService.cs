using LinkedinBot.DTO.Models;

namespace LinkedinBot.Infra.Interfaces.AppServices;

/// <summary>
/// SaaS cloud bot: one bot cycle (search, AI analysis, apply) for one of the current user's searches, with that user's
/// LinkedIn session and resume. Runs inside a job scope with the user already set. Throwing means the attempt failed
/// (it is retried).
/// </summary>
public interface ICloudBotRunAppService
{
    Task<CloudBotRunResult> RunAsync(long searchPreferenceId, CancellationToken cancellationToken);
}

/// <summary>
/// Outcome of a run that did not fail. <see cref="SkipReason"/> set = nothing was done; it is stored and shown to the
/// user, so it must be a fixed message, never an exception message.
/// </summary>
public record CloudBotRunResult(string? SkipReason = null)
{
    /// <summary>Set by the cycle when the LinkedIn access was not there or was lost during the run.</summary>
    public LinkedInAccess? LostAccess { get; init; }

    public static CloudBotRunResult Lost(LinkedInAccess access) => new() { LostAccess = access };

    public static CloudBotRunResult Done { get; } = new();
    public static CloudBotRunResult Skip(string reason) => new(reason);
}
