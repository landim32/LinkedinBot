using LinkedinBot.Domain.Saas.Models;
using LinkedinBot.Domain.Saas.Services.Interfaces;
using LinkedinBot.DTO.Models;

namespace LinkedinBot.Domain.Saas.Services;

/// <summary>
/// Cloud routing: incompatible → dismissed; compatible Easy Apply → applied; compatible external → skipped, because
/// external applications are never sent by the bot (the cloud has no human to send them).
/// </summary>
public class CloudJobRoutingService : ICloudJobRoutingService
{
    public CloudJobDecision Decide(JobListing job, bool shouldApply, CompatibilityResult compatibility)
    {
        ArgumentNullException.ThrowIfNull(job);
        ArgumentNullException.ThrowIfNull(compatibility);

        if (!shouldApply)
            return new CloudJobDecision(CloudJobAction.Dismiss, ApplicationStatus.Incompatible, compatibility.Reasoning);

        return job.IsEasyApply
            ? new CloudJobDecision(CloudJobAction.Apply)
            : new CloudJobDecision(CloudJobAction.Skip, ApplicationStatus.Skipped, UserJob.REASON_NOT_EASY_APPLY);
    }
}
