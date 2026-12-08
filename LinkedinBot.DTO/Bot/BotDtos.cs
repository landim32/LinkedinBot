using LinkedinBot.DTO.Models;

namespace LinkedinBot.DTO.Bot;

public record BotStatusInfo(
    bool Paused,
    DateTime? PausedAt,
    IReadOnlyList<BotScheduleInfo> Searches,
    IReadOnlyList<BotRunInfo> RecentRuns);

/// <summary>When each enabled search runs next (null = as soon as the dispatcher sees it).</summary>
public record BotScheduleInfo(Guid SearchPreferenceId, string Name, bool Enabled, int IntervalMinutes, DateTime? NextRunAt);

public record BotRunInfo(
    Guid Id,
    Guid SearchPreferenceId,
    string Status,
    int Attempts,
    string? Error,
    DateTime QueuedAt,
    DateTime? StartedAt,
    DateTime? FinishedAt)
{
    public static BotRunInfo From(BotRun r) => new(
        r.Id, r.SearchPreferenceId, r.Status.ToString(), r.Attempts, r.Error, r.QueuedAt, r.StartedAt, r.FinishedAt);
}

/// <summary>A search that is due, as seen by the dispatcher (all users).</summary>
public record DueSearch(Guid UserId, Guid SearchPreferenceId, int IntervalMinutes);
