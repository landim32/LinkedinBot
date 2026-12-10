using LinkedinBot.Domain.Saas.Models;
using LinkedinBot.Domain.Saas.Repositories.Interfaces;
using LinkedinBot.Domain.Saas.Services;
using LinkedinBot.Domain.Saas.Validators;
using LinkedinBot.DTO.Exceptions;
using LinkedinBot.DTO.SearchPreferences;
using Microsoft.Extensions.Logging.Abstractions;
using Moq;

namespace LinkedinBot.Tests.Domain.Services;

public class SearchPreferenceServiceTest
{
    private readonly Mock<ISearchPreferenceRepository> _repository = new();
    private readonly SearchPreferenceService _sut;

    public SearchPreferenceServiceTest()
    {
        _sut = new SearchPreferenceService(
            _repository.Object, new SearchPreferenceInsertInfoValidator(), NullLogger<SearchPreferenceService>.Instance);
    }

    private static SearchPreferenceInsertInfo Valid() => new() { Name = " Backend ", Keywords = " .NET developer " };

    private static SearchPreference Existing() => new()
    {
        SearchPreferenceId = 7,
        UserId = 5,
        Name = "Old",
        Keywords = "old",
        GeoId = "1",
        Distance = 100,
        ExperienceLevel = "1",
        RemoteFilter = "1",
        SalaryExpectation = 1,
        SearchIntervalMinutes = 60,
        CompatibilityThreshold = 0.9,
        Enabled = false,
        CreatedAt = new DateTime(2026, 1, 1, 0, 0, 0, DateTimeKind.Utc),
        UpdatedAt = new DateTime(2026, 1, 1, 0, 0, 0, DateTimeKind.Utc)
    };

    [Fact]
    public async Task CreateAsync_ShouldApplyDefaults_TrimAndInsertWithinTheLimit()
    {
        // Arrange
        SearchPreference? inserted = null;
        _repository.Setup(r => r.InsertWithinLimitAsync(It.IsAny<SearchPreference>(), SearchPreference.MAX_PER_USER))
            .Callback<SearchPreference, int>((p, _) => { p.SearchPreferenceId = 3; inserted = p; })
            .ReturnsAsync(true);

        // Act
        var result = await _sut.CreateAsync(Valid());

        // Assert
        Assert.NotNull(inserted);
        Assert.Equal(3, result.SearchPreferenceId);
        Assert.Equal("Backend", result.Name);
        Assert.Equal(".NET developer", result.Keywords);
        Assert.Equal(SearchPreference.DEFAULT_GEO_ID, result.GeoId);
        Assert.Equal(SearchPreference.DEFAULT_DISTANCE, result.Distance);
        Assert.Equal(SearchPreference.DEFAULT_EXPERIENCE_LEVEL, result.ExperienceLevel);
        Assert.Equal(SearchPreference.DEFAULT_REMOTE_FILTER, result.RemoteFilter);
        Assert.Equal(SearchPreference.DEFAULT_SALARY_EXPECTATION, result.SalaryExpectation);
        Assert.Equal(SearchPreference.DEFAULT_SEARCH_INTERVAL_MINUTES, result.SearchIntervalMinutes);
        Assert.Equal(SearchPreference.DEFAULT_COMPATIBILITY_THRESHOLD, result.CompatibilityThreshold);
        Assert.True(result.Enabled);
        Assert.Equal(DateTimeKind.Utc, result.CreatedAt.Kind);
        Assert.Equal(result.CreatedAt, result.UpdatedAt);
    }

    [Fact]
    public async Task CreateAsync_ShouldStoreCodeListsInCanonicalOrder()
    {
        // Arrange
        var info = Valid();
        info.ExperienceLevel = "5, 3";
        info.RemoteFilter = "3,1";
        _repository.Setup(r => r.InsertWithinLimitAsync(It.IsAny<SearchPreference>(), It.IsAny<int>())).ReturnsAsync(true);

        // Act
        var result = await _sut.CreateAsync(info);

        // Assert
        Assert.Equal("3,5", result.ExperienceLevel);
        Assert.Equal("1,3", result.RemoteFilter);
    }

    [Fact]
    public async Task CreateAsync_ShouldThrowConflict_WhenTheLimitWasReached()
    {
        // Arrange
        _repository.Setup(r => r.InsertWithinLimitAsync(It.IsAny<SearchPreference>(), It.IsAny<int>())).ReturnsAsync(false);

        // Act
        var exception = await Assert.ThrowsAsync<ConflictException>(() => _sut.CreateAsync(Valid()));

        // Assert
        Assert.Equal(SearchPreferenceService.LIMIT_REACHED, exception.Message);
    }

    [Fact]
    public async Task CreateAsync_ShouldThrowValidation_AndNotTouchTheRepository_WhenInvalid()
    {
        // Arrange
        var info = Valid();
        info.Distance = 7;

        // Act
        var exception = await Assert.ThrowsAsync<ValidationException>(() => _sut.CreateAsync(info));

        // Assert
        Assert.True(exception.Errors.ContainsKey("distance"));
        _repository.VerifyNoOtherCalls();
    }

    [Fact]
    public async Task UpdateAsync_ShouldReplaceEveryField_AndKeepCreatedAt()
    {
        // Arrange
        var existing = Existing();
        _repository.Setup(r => r.GetByIdAsync(7)).ReturnsAsync(existing);

        // Act
        var result = await _sut.UpdateAsync(7, Valid());

        // Assert
        _repository.Verify(r => r.UpdateAsync(existing), Times.Once);
        Assert.Equal("Backend", result.Name);
        Assert.Equal(SearchPreference.DEFAULT_GEO_ID, result.GeoId);
        Assert.Equal(SearchPreference.DEFAULT_SEARCH_INTERVAL_MINUTES, result.SearchIntervalMinutes);
        Assert.True(result.Enabled);
        Assert.Equal(5, existing.UserId);
        Assert.Equal(new DateTime(2026, 1, 1, 0, 0, 0, DateTimeKind.Utc), result.CreatedAt);
        Assert.True(result.UpdatedAt > result.CreatedAt);
    }

    [Fact]
    public async Task UpdateAsync_ShouldThrowNotFound_WhenTheSearchIsNotOfTheUser()
    {
        // Arrange
        _repository.Setup(r => r.GetByIdAsync(99)).ReturnsAsync((SearchPreference?)null);

        // Act + Assert
        await Assert.ThrowsAsync<NotFoundException>(() => _sut.UpdateAsync(99, Valid()));
        _repository.Verify(r => r.UpdateAsync(It.IsAny<SearchPreference>()), Times.Never);
    }

    [Fact]
    public async Task GetAsync_ShouldReturnTheSearch_OrThrowNotFound()
    {
        // Arrange
        _repository.Setup(r => r.GetByIdAsync(7)).ReturnsAsync(Existing());

        // Act
        var found = await _sut.GetAsync(7);

        // Assert
        Assert.Equal("Old", found.Name);
        await Assert.ThrowsAsync<NotFoundException>(() => _sut.GetAsync(8));
    }

    [Fact]
    public async Task ListAsync_ShouldMapEveryRow()
    {
        // Arrange
        _repository.Setup(r => r.ListAsync()).ReturnsAsync([Existing(), Existing()]);

        // Act
        var list = await _sut.ListAsync();

        // Assert
        Assert.Equal(2, list.Count);
        Assert.All(list, p => Assert.Equal(7, p.SearchPreferenceId));
    }

    [Fact]
    public async Task DeleteAsync_ShouldDeleteTheSearch_OrThrowNotFound()
    {
        // Arrange
        var existing = Existing();
        _repository.Setup(r => r.GetByIdAsync(7)).ReturnsAsync(existing);

        // Act
        await _sut.DeleteAsync(7);

        // Assert
        _repository.Verify(r => r.DeleteAsync(existing), Times.Once);
        await Assert.ThrowsAsync<NotFoundException>(() => _sut.DeleteAsync(8));
    }
}
