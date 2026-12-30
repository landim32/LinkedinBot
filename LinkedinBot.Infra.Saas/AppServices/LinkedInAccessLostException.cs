using LinkedinBot.DTO.Models;

namespace LinkedinBot.Infra.Saas.AppServices;

/// <summary>Stops the cycle: LinkedIn logged the run out. Never caught by the per-job error handling.</summary>
internal sealed class LinkedInAccessLostException : Exception
{
    public LinkedInAccessLostException(LinkedInAccess access) : base("The LinkedIn access was lost.") => Access = access;

    public LinkedInAccess Access { get; }
}
