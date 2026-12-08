using LinkedinBot.Domain.Saas.Services.Interfaces;
using LinkedinBot.DTO.Exceptions;
using LinkedinBot.DTO.Jobs;
using LinkedinBot.DTO.Models;
using LinkedinBot.Infra.Interfaces.AppServices;

namespace LinkedinBot.Domain.Saas.Services;

public class JobService : IJobService
{
    public const int MAX_PAGE_SIZE = 100;

    private readonly IUserJobAppService _jobs;

    public JobService(IUserJobAppService jobs)
    {
        _jobs = jobs;
    }

    public async Task<PagedResult<UserJobInfo>> ListAsync(JobQueryInfo query)
    {
        var errors = new Dictionary<string, string[]>();
        if (query.Page < 1)
            errors[nameof(query.Page)] = ["Must be 1 or more."];
        if (query.PageSize is < 1 or > MAX_PAGE_SIZE)
            errors[nameof(query.PageSize)] = [$"Between 1 and {MAX_PAGE_SIZE}."];
        var statuses = ParseStatuses(query.Status, errors);
        if (errors.Count > 0)
            throw new ValidationException(errors);

        var (items, total) = await _jobs.ListAsync(statuses, query.SearchPreferenceId,
            (query.Page - 1) * query.PageSize, query.PageSize);
        return new PagedResult<UserJobInfo>(items.Select(UserJobInfo.From).ToList(), total, query.Page, query.PageSize);
    }

    public async Task<UserJobDetailInfo> GetAsync(int id)
    {
        var job = await _jobs.GetAsync(id) ?? throw new NotFoundException();
        var transitions = await _jobs.ListTransitionsAsync(id);
        return new UserJobDetailInfo(UserJobInfo.From(job), job.Description,
            transitions.Select(JobStatusTransitionInfo.Of).ToList());
    }

    /// <summary>"ManualPending, applied" → [ManualPending, Applied] (names, case-insensitive; numbers are rejected).</summary>
    internal static List<JobStatus> ParseStatuses(string? value, Dictionary<string, string[]> errors)
    {
        var result = new List<JobStatus>();
        if (string.IsNullOrWhiteSpace(value))
            return result;

        foreach (var part in value.Split(',', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries))
        {
            if (!part.All(char.IsLetter) || !Enum.TryParse<JobStatus>(part, ignoreCase: true, out var status))
            {
                errors["Status"] = [$"Unknown status '{part}'. Use: {string.Join(", ", Enum.GetNames<JobStatus>())}."];
                return result;
            }
            if (!result.Contains(status))
                result.Add(status);
        }
        return result;
    }
}
