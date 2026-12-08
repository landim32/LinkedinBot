using LinkedinBot.DTO.Models;

namespace LinkedinBot.Infra.Interfaces.AppServices;

/// <summary>SaaS: the current user's bot switch (tenant-filtered).</summary>
public interface IBotStateAppService
{
    Task<BotState?> GetAsync();

    /// <summary>Creates or updates the current user's state.</summary>
    Task SaveAsync(BotState state);
}
