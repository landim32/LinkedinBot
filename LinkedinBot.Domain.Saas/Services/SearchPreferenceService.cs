using LinkedinBot.Domain.Saas.Services.Interfaces;
using LinkedinBot.Domain.Saas.Validators;
using LinkedinBot.DTO.Exceptions;
using LinkedinBot.DTO.Models;
using LinkedinBot.DTO.SearchPreferences;
using LinkedinBot.Infra.Interfaces.AppServices;

namespace LinkedinBot.Domain.Saas.Services;

/// <summary>
/// CRUD of the current user's job searches. The repository is scoped to the user, so another user's id
/// is simply "not found".
/// </summary>
public class SearchPreferenceService : ISearchPreferenceService
{
    private readonly ISearchPreferenceAppService _repository;

    public SearchPreferenceService(ISearchPreferenceAppService repository)
    {
        _repository = repository;
    }

    public async Task<IReadOnlyList<SearchPreferenceInfo>> ListAsync() =>
        (await _repository.ListAsync()).Select(SearchPreferenceInfo.From).ToList();

    public async Task<SearchPreferenceInfo> GetAsync(Guid id) =>
        SearchPreferenceInfo.From(await FindAsync(id));

    public async Task<SearchPreferenceInfo> CreateAsync(SearchPreferenceInsertInfo info)
    {
        Validate(info);

        if (await _repository.CountAsync() >= SearchPreferenceValidator.MaxPerUser)
            throw new ConflictException($"Limit of {SearchPreferenceValidator.MaxPerUser} searches reached.");

        var now = DateTime.UtcNow;
        var preference = new SearchPreference { Id = Guid.NewGuid(), CreatedAt = now, UpdatedAt = now };
        SearchPreferenceValidator.Apply(info, preference);
        await _repository.AddAsync(preference);

        return SearchPreferenceInfo.From(preference);
    }

    public async Task<SearchPreferenceInfo> UpdateAsync(Guid id, SearchPreferenceInsertInfo info)
    {
        Validate(info);
        var preference = await FindAsync(id);

        SearchPreferenceValidator.Apply(info, preference);
        preference.UpdatedAt = DateTime.UtcNow;
        await _repository.UpdateAsync(preference);

        return SearchPreferenceInfo.From(preference);
    }

    public async Task DeleteAsync(Guid id) =>
        await _repository.DeleteAsync(await FindAsync(id));

    private async Task<SearchPreference> FindAsync(Guid id) =>
        await _repository.GetAsync(id) ?? throw new NotFoundException();

    private static void Validate(SearchPreferenceInsertInfo info)
    {
        var errors = SearchPreferenceValidator.Validate(info);
        if (errors.Count > 0)
            throw new ValidationException(errors);
    }
}
