using LinkedinBot.Domain.Saas.Models;
using LinkedinBot.Domain.Saas.Services.Interfaces;
using LinkedinBot.DTO.Models;

namespace LinkedinBot.Domain.Saas.Services;

/// <summary>
/// Cloud routing: incompatible → Incompatible (dismissed); compatible Easy Apply → AutoApply; compatible external →
/// ManualPending, because external applications are never sent by the bot (the user sends them); compatible with an
/// unknown apply kind → Retry (never treated as external).
/// </summary>
public class CloudJobRoutingService : ICloudJobRoutingService
{
    public bool BelongsToExternalPass(JobListing listing, UserJob? tracked) =>
        listing.Kind == ApplyKind.External || (listing.Kind == ApplyKind.None && tracked is not null);

    public CloudJobDecision Decide(JobListing listing, UserJob job)
    {
        ArgumentNullException.ThrowIfNull(listing);
        ArgumentNullException.ThrowIfNull(job);

        if (!job.ShouldApply)
            return new CloudJobDecision(CloudJobAction.Dismiss, JobStatus.Incompatible, job.AiMessage);

        return listing.Kind switch
        {
            ApplyKind.EasyApply => new CloudJobDecision(CloudJobAction.Apply, JobStatus.AutoApply, UserJob.REASON_AUTO_APPLY),
            ApplyKind.External => new CloudJobDecision(CloudJobAction.Skip, JobStatus.ManualPending,
                UserJob.REASON_NOT_EASY_APPLY, PendingReasonCode.ExternalApplication),
            _ => new CloudJobDecision(CloudJobAction.Retry, job.Status, UserJob.REASON_APPLY_KIND_UNKNOWN)
        };
    }
}
