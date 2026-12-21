using FluentValidation;
using LinkedinBot.Domain.Saas.Models;
using LinkedinBot.DTO.Jobs;

namespace LinkedinBot.Domain.Saas.Validators;

/// <summary>Query of GET api/jobs (skill dotnet-fluent-validation). The page is bounded, so the offset never overflows.</summary>
public class JobQueryInfoValidator : AbstractValidator<JobQueryInfo>
{
    public const int MAX_PAGE = 10_000;
    public const int MAX_PAGE_SIZE = 100;

    public JobQueryInfoValidator()
    {
        RuleFor(x => x.Page)
            .InclusiveBetween(1, MAX_PAGE)
            .WithMessage($"Page must be between 1 and {MAX_PAGE}.");

        RuleFor(x => x.PageSize)
            .InclusiveBetween(1, MAX_PAGE_SIZE)
            .WithMessage($"PageSize must be between 1 and {MAX_PAGE_SIZE}.");

        RuleFor(x => x.Status)
            .Must(v => TryParseStatuses(v, out _))
            .WithMessage($"Status must be one or more of: {string.Join(", ", Enum.GetNames<JobStatus>())} (comma separated).");

        RuleFor(x => x.SearchPreferenceId)
            .GreaterThan(0).WithMessage("SearchPreferenceId must be greater than 0.")
            .When(x => x.SearchPreferenceId.HasValue);
    }

    /// <summary>"ManualPending, applied" → [ManualPending, Applied]. Names only (numbers are rejected), case-insensitive, no duplicates.</summary>
    public static bool TryParseStatuses(string? value, out List<JobStatus> statuses)
    {
        statuses = [];
        if (string.IsNullOrWhiteSpace(value))
            return true;

        foreach (var part in value.Split(',', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries))
        {
            if (!part.All(char.IsAsciiLetter) || !Enum.TryParse<JobStatus>(part, ignoreCase: true, out var status))
            {
                statuses = [];
                return false;
            }
            if (!statuses.Contains(status))
                statuses.Add(status);
        }
        return true;
    }
}
