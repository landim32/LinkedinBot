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
    /// <param name="listing">The job as collected by this run (Easy Apply or external).</param>
    /// <param name="job">The tracked job, already analyzed (its AI reasoning is the reason of an incompatible job).</param>
    CloudJobDecision Decide(JobListing listing, UserJob job);
}
