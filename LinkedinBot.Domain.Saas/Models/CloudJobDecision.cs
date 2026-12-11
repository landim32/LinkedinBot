using LinkedinBot.DTO.Models;

namespace LinkedinBot.Domain.Saas.Models;

/// <summary>What the cloud bot does with an analyzed job (decided by <c>CloudJobRoutingService</c>).</summary>
public enum CloudJobAction
{
    /// <summary>Compatible Easy Apply job: the bot applies.</summary>
    Apply = 1,

    /// <summary>Below the search's threshold: recorded as Incompatible and dismissed from the feed.</summary>
    Dismiss = 2,

    /// <summary>Compatible but external: the cloud never applies outside LinkedIn (the user sends it).</summary>
    Skip = 3
}

/// <summary>Decision for one job: the action and, when it is not applied, the status and fixed reason to record.</summary>
public record CloudJobDecision(CloudJobAction Action, ApplicationStatus? Status = null, string? Reason = null);
