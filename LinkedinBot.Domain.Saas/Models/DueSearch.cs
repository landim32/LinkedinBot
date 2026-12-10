namespace LinkedinBot.Domain.Saas.Models;

/// <summary>A search that is due, as seen by the CloudWorker dispatcher (all users). Never exposed by the API.</summary>
public record DueSearch(long UserId, long SearchPreferenceId, int SearchIntervalMinutes);
