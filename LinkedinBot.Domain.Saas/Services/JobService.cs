using System.Text.Json;
using FluentValidation;
using LinkedinBot.Domain.Saas.Models;
using LinkedinBot.Domain.Saas.Repositories.Interfaces;
using LinkedinBot.Domain.Saas.Services.Interfaces;
using LinkedinBot.Domain.Saas.Validators;
using LinkedinBot.DTO.Exceptions;
using LinkedinBot.DTO.Jobs;

namespace LinkedinBot.Domain.Saas.Services;

/// <summary>
/// The current user's jobs (panel). The repository only sees the current user's rows, so another user's job is
/// "not found" (404, the resource is not revealed).
/// </summary>
public class JobService : IJobService
{
    private readonly IUserJobRepository _jobs;
    private readonly IValidator<JobQueryInfo> _validator;

    public JobService(IUserJobRepository jobs, IValidator<JobQueryInfo> validator)
    {
        _jobs = jobs;
        _validator = validator;
    }

    public async Task<PagedResultInfo<UserJobInfo>> ListAsync(JobQueryInfo query)
    {
        await _validator.ValidateOrThrowAsync(query);
        JobQueryInfoValidator.TryParseStatuses(query.Status, out var statuses);

        // Page ≤ MAX_PAGE and PageSize ≤ MAX_PAGE_SIZE (validated), so the offset fits an int.
        var skip = (query.Page - 1) * query.PageSize;
        var (items, total) = await _jobs.ListAsync(statuses, query.SearchPreferenceId, skip, query.PageSize);
        return new PagedResultInfo<UserJobInfo>
        {
            Items = items.Select(j => Fill(new UserJobInfo(), j)).ToList(),
            Total = total,
            Page = query.Page,
            PageSize = query.PageSize
        };
    }

    public async Task<UserJobDetailInfo> GetAsync(long userJobId)
    {
        var job = await _jobs.GetByIdAsync(userJobId) ?? throw new NotFoundException("Job not found.");
        var transitions = await _jobs.ListTransitionsAsync(userJobId);

        var info = Fill(new UserJobDetailInfo(), job);
        info.Description = job.Description;
        info.Transitions = transitions.Select(ToInfo).ToList();
        info.UnansweredQuestions = (await _jobs.ListUnansweredQuestionsAsync(userJobId)).Select(ToInfo).ToList();
        return info;
    }

    internal static T Fill<T>(T info, UserJob job) where T : UserJobInfo
    {
        info.UserJobId = job.UserJobId;
        info.SearchPreferenceId = job.SearchPreferenceId;
        info.JobUrl = job.JobUrl;
        info.Title = job.Title;
        info.Company = job.Company;
        info.Location = job.Location;
        info.Status = job.Status.ToString();
        info.Reason = job.Reason;
        info.ExternalApplyUrl = job.ExternalApplyUrl;
        info.PendingReasonCode = job.PendingReasonCode?.ToString();
        info.PendingStep = job.PendingStep;
        info.DiscardUnconfirmed = job.DiscardUnconfirmed;
        info.ConfidenceScore = job.ConfidenceScore;
        info.AiMessage = job.AiMessage;
        info.KeyMatchingSkills = ParseList(job.KeyMatchingSkills);
        info.MissingRequirements = ParseList(job.MissingRequirements);
        info.FoundAt = job.FoundAt;
        info.AnalyzedAt = job.AnalyzedAt;
        info.AppliedAt = job.AppliedAt;
        info.UpdatedAt = job.UpdatedAt;
        return info;
    }

    internal static JobStatusTransitionInfo ToInfo(JobStatusTransition transition) => new()
    {
        FromStatus = transition.FromStatus?.ToString(),
        ToStatus = transition.ToStatus.ToString(),
        Reason = transition.Reason,
        Score = transition.Score,
        CreatedAt = transition.CreatedAt
    };

    private static UnansweredQuestionInfo ToInfo(JobUnansweredQuestion question) => new()
    {
        Question = question.Question,
        FieldType = question.FieldType.ToString(),
        Options = ParseList(question.Options)
    };

    /// <summary>Skills and options are stored as JSON arrays; anything unreadable (e.g. cut at the column limit) shows as empty.</summary>
    internal static List<string> ParseList(string? json)
    {
        if (string.IsNullOrWhiteSpace(json))
            return [];
        try
        {
            return JsonSerializer.Deserialize<List<string>>(json)?.Where(s => s is not null).ToList() ?? [];
        }
        catch (JsonException)
        {
            return [];
        }
    }
}
