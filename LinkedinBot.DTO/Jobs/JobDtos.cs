using System.Text.Json;
using LinkedinBot.DTO.Models;

namespace LinkedinBot.DTO.Jobs;

/// <summary>Filter of GET /api/jobs. <see cref="Status"/>: one or more statuses, comma separated (e.g. "ManualPending,AutoApply").</summary>
public record JobQueryInfo(string? Status = null, Guid? SearchPreferenceId = null, int Page = 1, int PageSize = 20);

public record PagedResult<T>(IReadOnlyList<T> Items, int Total, int Page, int PageSize);

public record UserJobInfo(
    int Id,
    string JobUrl,
    string Title,
    string Company,
    string Location,
    string Status,
    string? Reason,
    double? ConfidenceScore,
    string? AiMessage,
    IReadOnlyList<string> KeyMatchingSkills,
    IReadOnlyList<string> MissingRequirements,
    Guid? SearchPreferenceId,
    DateTime FoundAt,
    DateTime? AnalyzedAt,
    DateTime? AppliedAt,
    DateTime UpdatedAt)
{
    public static UserJobInfo From(UserJob j) => new(
        j.Id, j.JobUrl, j.Title, j.Company, j.Location, j.JobStatus.ToString(), j.Reason, j.ConfidenceScore, j.AiMessage,
        ParseList(j.KeyMatchingSkills), ParseList(j.MissingRequirements), j.SearchPreferenceId, j.FoundAt,
        j.JobStatus == JobStatus.Found ? null : j.AnalyzedAt, j.AppliedAt, j.UpdatedAt);

    private static IReadOnlyList<string> ParseList(string? json)
    {
        if (string.IsNullOrWhiteSpace(json))
            return [];
        try { return JsonSerializer.Deserialize<List<string>>(json) ?? []; }
        catch (JsonException) { return []; }
    }
}

public record JobStatusTransitionInfo(string? FromStatus, string ToStatus, string? Reason, double? Score, DateTime At)
{
    public static JobStatusTransitionInfo Of(JobStatusTransition t) =>
        new(t.FromStatus?.ToString(), t.ToStatus.ToString(), t.Reason, t.Score, t.At);
}

public record UserJobDetailInfo(UserJobInfo Job, string? Description, IReadOnlyList<JobStatusTransitionInfo> Transitions);
