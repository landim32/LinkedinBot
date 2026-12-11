using LinkedinBot.Domain.Saas.Models;
using LinkedinBot.DTO.Models;

namespace LinkedinBot.Domain.Saas.Services.Interfaces;

/// <summary>
/// Cloud bot: decides what to do with a job after the AI analysis (constitution, Principle IV: application decisions
/// are not taken in Infra). The compatibility threshold itself is applied by the local bot's JobAnalyzerService with the
/// search's CompatibilityThreshold.
/// </summary>
public interface ICloudJobRoutingService
{
    /// <param name="shouldApply">The analyzer's verdict (compatible and at or above the search's threshold).</param>
    /// <param name="compatibility">The AI analysis; its reasoning is kept as the reason of an incompatible job.</param>
    CloudJobDecision Decide(JobListing job, bool shouldApply, CompatibilityResult compatibility);
}
