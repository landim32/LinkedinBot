using LinkedinBot.Domain.Services.Interfaces;
using LinkedinBot.DTO.Models;

namespace LinkedinBot.Domain.Services;

/// <inheritdoc cref="IJobRoutingService" />
public class JobRoutingService : IJobRoutingService
{
    public RouteDecision Route(ApplicationMode mode, ApplyKind kind)
    {
        if (kind == ApplyKind.None)
            return new RouteDecision(RouteAction.Skip, "No pursuable apply button on this posting");

        return mode switch
        {
            ApplicationMode.EasyApplyOnly => kind == ApplyKind.EasyApply
                ? new RouteDecision(RouteAction.ApplyEasy, null)
                : new RouteDecision(RouteAction.Skip, "External posting; mode is EasyApplyOnly"),

            ApplicationMode.ExternalOnly => kind == ApplyKind.External
                ? new RouteDecision(RouteAction.PrepareExternal, null)
                : new RouteDecision(RouteAction.Skip, "Easy Apply posting; mode is ExternalOnly"),

            ApplicationMode.Both => kind == ApplyKind.EasyApply
                ? new RouteDecision(RouteAction.ApplyEasy, null)
                : new RouteDecision(RouteAction.PrepareExternal, null),

            _ => new RouteDecision(RouteAction.Skip, $"Unknown application mode '{mode}'")
        };
    }
}
