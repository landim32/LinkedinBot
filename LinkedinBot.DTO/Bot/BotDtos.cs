namespace LinkedinBot.DTO.Bot;

// JSON uses the ASP.NET Core camelCase policy (constitution: no [JsonPropertyName] unless needed).

/// <summary>The logged-in user's cloud bot: pause switch, next run of each search and the latest runs. Dates are UTC.</summary>
public class BotStatusInfo
{
    public bool Paused { get; set; }
    public DateTime? PausedAt { get; set; }
    public List<BotScheduleInfo> Searches { get; set; } = [];
    public List<BotRunInfo> RecentRuns { get; set; } = [];
}

/// <summary>When a search runs next (null = as soon as the dispatcher sees it).</summary>
public class BotScheduleInfo
{
    public long SearchPreferenceId { get; set; }
    public string Name { get; set; } = string.Empty;
    public bool Enabled { get; set; }
    public int SearchIntervalMinutes { get; set; }
    public DateTime? NextRunAt { get; set; }
}

/// <summary>
/// One execution of the cloud bot. <see cref="Status"/>: Queued, Running, Retrying, Succeeded, Skipped or DeadLetter.
/// <see cref="Reason"/> is a fixed, generic message (why it was skipped or failed), never an exception message.
/// </summary>
public class BotRunInfo
{
    public long BotRunId { get; set; }

    /// <summary>Null when the search was deleted afterwards.</summary>
    public long? SearchPreferenceId { get; set; }

    public string Status { get; set; } = string.Empty;
    public int Attempts { get; set; }
    public string? Reason { get; set; }
    public DateTime QueuedAt { get; set; }
    public DateTime? StartedAt { get; set; }
    public DateTime? FinishedAt { get; set; }
}
