using LinkedinBot.DTO.Models;

namespace LinkedinBot.Infra.Interfaces.AppServices;

/// <summary>SaaS: the current user's bot runs (tenant-filtered, read-only for the panel).</summary>
public interface IBotRunAppService
{
    /// <summary>Most recent first.</summary>
    Task<List<BotRun>> ListRecentAsync(int take);
}
