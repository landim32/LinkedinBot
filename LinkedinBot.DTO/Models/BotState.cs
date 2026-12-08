namespace LinkedinBot.DTO.Models;

/// <summary>SaaS: per-user cloud bot switch (pause/resume from the panel). No row = running.</summary>
public class BotState
{
    public Guid UserId { get; set; }
    public bool Paused { get; set; }
    public DateTime? PausedAt { get; set; }
    public DateTime UpdatedAt { get; set; }
}
