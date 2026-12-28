using LinkedinBot.Domain.Saas.Models;
using LinkedinBot.DTO.Models;

namespace LinkedinBot.Domain.Saas.Services.Interfaces;

/// <summary>
/// Cloud bot: decides what to do with an analyzed job (constitution, Principle IV: application decisions are not taken
/// in Infra). The compatibility threshold itself is applied by the local bot's JobAnalyzerService with the search's
/// CompatibilityThreshold, and stored as <see cref="UserJob.ShouldApply"/>.
/// </summary>
public interface ICloudJobRoutingService
{
    /// <param name="listing">The job as collected by this run (Easy Apply, external or unknown).</param>
    /// <param name="job">The tracked job, Analyzed or AutoApply (its AI reasoning is the reason of an incompatible job).</param>
    CloudJobDecision Decide(JobListing listing, UserJob job);

    /// <summary>
    /// Whether a job of the search without the Easy Apply filter is handled: external ones always, unknown ones only
    /// when already tracked, Easy Apply never (the first search takes care of them).
    /// </summary>
    bool BelongsToExternalPass(JobListing listing, UserJob? tracked);
}
