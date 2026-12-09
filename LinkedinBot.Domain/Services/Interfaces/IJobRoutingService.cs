using LinkedinBot.DTO.Models;

namespace LinkedinBot.Domain.Services.Interfaces;

/// <summary>
/// What to do with one posting, given the active application mode.
/// </summary>
public enum RouteAction
{
    /// <summary>Apply automatically through the LinkedIn Easy Apply modal.</summary>
    ApplyEasy,

    /// <summary>Open the employer's site in its own tab and pre-fill it for the human.</summary>
    PrepareExternal,

    /// <summary>Do not pursue this posting.</summary>
    Skip
}

public readonly record struct RouteDecision(RouteAction Action, string? Reason);

/// <summary>
/// Decides which postings are pursued and how. A pure business rule with no I/O, so Console and
/// Worker decide identically.
/// </summary>
public interface IJobRoutingService
{
    RouteDecision Route(ApplicationMode mode, ApplyKind kind);
}
