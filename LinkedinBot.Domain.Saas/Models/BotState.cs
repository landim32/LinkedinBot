namespace LinkedinBot.Domain.Saas.Models;

/// <summary>SaaS: the user's cloud bot switch, paused/resumed from the panel (table saas.bot_states). No row = running.</summary>
public class BotState
{
    public long BotStateId { get; set; }
    public long UserId { get; set; }
    public bool Paused { get; set; }
    public DateTime? PausedAt { get; set; }
    public DateTime UpdatedAt { get; set; }
}
