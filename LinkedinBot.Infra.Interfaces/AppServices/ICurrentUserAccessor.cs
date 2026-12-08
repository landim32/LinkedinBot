namespace LinkedinBot.Infra.Interfaces.AppServices;

/// <summary>
/// SaaS: provides the id of the user (tenant) the current operation runs for.
/// All SaaS user-owned data is written with and filtered by this id.
/// </summary>
public interface ICurrentUserAccessor
{
    Guid UserId { get; }
}
