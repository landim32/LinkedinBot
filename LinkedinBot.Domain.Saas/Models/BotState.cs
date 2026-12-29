using LinkedinBot.DTO.Models;

namespace LinkedinBot.Domain.Saas.Models;

/// <summary>
/// SaaS: the user's cloud bot switch (table saas.bot_states). No row = running. <see cref="Paused"/> is only the user's
/// own pause; a lost LinkedIn access is kept apart (<see cref="AccessLostAt"/>), so neither erases the other.
/// </summary>
public class BotState
{
    public long BotStateId { get; set; }
    public long UserId { get; set; }
    public bool Paused { get; set; }
    public DateTime? PausedAt { get; set; }
    public DateTime UpdatedAt { get; set; }

    /// <summary>Set = stopped because the LinkedIn access was lost.</summary>
    public DateTime? AccessLostAt { get; set; }

    /// <summary>Set together with <see cref="AccessLostAt"/>.</summary>
    public LinkedInAccess? AccessLostReason { get; set; }

    /// <summary>Runs in a row whose access could not be confirmed.</summary>
    public int UnconfirmedRuns { get; set; }

    /// <summary>After an unconfirmed access: no run starts before this time. Null = no wait.</summary>
    public DateTime? AccessRetryAt { get; set; }

    public bool IsStopped => Paused || AccessLostAt != null;
}
