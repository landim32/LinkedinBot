using FluentValidation;
using LinkedinBot.Domain.Saas.Models;
using LinkedinBot.Domain.Saas.Repositories.Interfaces;
using LinkedinBot.Domain.Saas.Services.Interfaces;
using LinkedinBot.Domain.Saas.Validators;
using LinkedinBot.DTO.Exceptions;
using LinkedinBot.DTO.SearchPreferences;
using Microsoft.Extensions.Logging;

namespace LinkedinBot.Domain.Saas.Services;

/// <summary>
/// CRUD of the current user's job searches. The repository only sees the current user's rows, so another user's
/// id is "not found" (404, the resource is not revealed).
/// </summary>
public class SearchPreferenceService : ISearchPreferenceService
{
    public static readonly string LIMIT_REACHED =
        $"Limit of {SearchPreference.MAX_PER_USER} search preferences reached.";

    private readonly ISearchPreferenceRepository _repository;
    private readonly IValidator<SearchPreferenceInsertInfo> _validator;
    private readonly ILogger<SearchPreferenceService> _logger;

    public SearchPreferenceService(
        ISearchPreferenceRepository repository,
        IValidator<SearchPreferenceInsertInfo> validator,
        ILogger<SearchPreferenceService> logger)
    {
        _repository = repository;
        _validator = validator;
        _logger = logger;
    }

    public async Task<IReadOnlyList<SearchPreferenceInfo>> ListAsync() =>
        (await _repository.ListAsync()).Select(ToInfo).ToList();

    public async Task<SearchPreferenceInfo> GetAsync(long searchPreferenceId) =>
        ToInfo(await FindAsync(searchPreferenceId));

    public async Task<SearchPreferenceInfo> CreateAsync(SearchPreferenceInsertInfo info)
    {
        await _validator.ValidateOrThrowAsync(info);

        var now = DateTime.UtcNow;
        var preference = new SearchPreference { CreatedAt = now, UpdatedAt = now };
        Apply(info, preference);

        if (!await _repository.InsertWithinLimitAsync(preference, SearchPreference.MAX_PER_USER))
            throw new ConflictException(LIMIT_REACHED);

        _logger.LogInformation("Search preference {SearchPreferenceId} created for user {UserId}.",
            preference.SearchPreferenceId, preference.UserId);
        return ToInfo(preference);
    }

    public async Task<SearchPreferenceInfo> UpdateAsync(long searchPreferenceId, SearchPreferenceInsertInfo info)
    {
        await _validator.ValidateOrThrowAsync(info);
        var preference = await FindAsync(searchPreferenceId);

        Apply(info, preference);
        preference.UpdatedAt = DateTime.UtcNow;
        await _repository.UpdateAsync(preference);

        _logger.LogInformation("Search preference {SearchPreferenceId} updated for user {UserId}.",
            preference.SearchPreferenceId, preference.UserId);
        return ToInfo(preference);
    }

    public async Task DeleteAsync(long searchPreferenceId)
    {
        var preference = await FindAsync(searchPreferenceId);
        await _repository.DeleteAsync(preference);

        _logger.LogInformation("Search preference {SearchPreferenceId} deleted for user {UserId}.",
            preference.SearchPreferenceId, preference.UserId);
    }

    private async Task<SearchPreference> FindAsync(long searchPreferenceId) =>
        await _repository.GetByIdAsync(searchPreferenceId) ?? throw new NotFoundException("Search preference not found.");

    /// <summary>Copies a validated request into the entity (PUT replaces everything); omitted fields get the defaults.</summary>
    internal static void Apply(SearchPreferenceInsertInfo info, SearchPreference preference)
    {
        preference.Name = info.Name.Trim();
        preference.Keywords = info.Keywords.Trim();
        preference.GeoId = info.GeoId ?? SearchPreference.DEFAULT_GEO_ID;
        preference.Distance = info.Distance ?? SearchPreference.DEFAULT_DISTANCE;
        preference.ExperienceLevel = info.ExperienceLevel is null
            ? SearchPreference.DEFAULT_EXPERIENCE_LEVEL
            : SearchPreferenceInsertInfoValidator.NormalizeCodeList(info.ExperienceLevel);
        preference.RemoteFilter = info.RemoteFilter is null
            ? SearchPreference.DEFAULT_REMOTE_FILTER
            : SearchPreferenceInsertInfoValidator.NormalizeCodeList(info.RemoteFilter);
        preference.SalaryExpectation = info.SalaryExpectation ?? SearchPreference.DEFAULT_SALARY_EXPECTATION;
        preference.SearchIntervalMinutes = info.SearchIntervalMinutes ?? SearchPreference.DEFAULT_SEARCH_INTERVAL_MINUTES;
        preference.CompatibilityThreshold = info.CompatibilityThreshold ?? SearchPreference.DEFAULT_COMPATIBILITY_THRESHOLD;
        preference.Enabled = info.Enabled ?? true;
    }

    internal static SearchPreferenceInfo ToInfo(SearchPreference p) => new()
    {
        SearchPreferenceId = p.SearchPreferenceId,
        Name = p.Name,
        Keywords = p.Keywords,
        GeoId = p.GeoId,
        Distance = p.Distance,
        ExperienceLevel = p.ExperienceLevel,
        RemoteFilter = p.RemoteFilter,
        SalaryExpectation = p.SalaryExpectation,
        SearchIntervalMinutes = p.SearchIntervalMinutes,
        CompatibilityThreshold = p.CompatibilityThreshold,
        Enabled = p.Enabled,
        CreatedAt = p.CreatedAt,
        UpdatedAt = p.UpdatedAt
    };
}
