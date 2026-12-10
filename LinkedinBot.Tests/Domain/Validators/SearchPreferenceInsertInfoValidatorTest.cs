using LinkedinBot.Domain.Saas.Validators;
using LinkedinBot.DTO.SearchPreferences;
using AppValidationException = LinkedinBot.DTO.Exceptions.ValidationException;

namespace LinkedinBot.Tests.Domain.Validators;

public class SearchPreferenceInsertInfoValidatorTest
{
    private readonly SearchPreferenceInsertInfoValidator _sut = new();

    private static SearchPreferenceInsertInfo Valid() => new() { Name = "Backend", Keywords = ".NET developer" };

    [Fact]
    public void Validate_ShouldAccept_OnlyRequiredFields()
    {
        // Act
        var result = _sut.Validate(Valid());

        // Assert
        Assert.True(result.IsValid);
    }

    [Fact]
    public void Validate_ShouldAccept_AllFieldsAtTheirLimits()
    {
        // Arrange
        var info = Valid();
        info.Name = new string('n', 100);
        info.Keywords = new string('k', 200);
        info.GeoId = "106057199";
        info.Distance = 100;
        info.ExperienceLevel = "6, 1";
        info.RemoteFilter = "1,2,3";
        info.SalaryExpectation = 10_000_000;
        info.SearchIntervalMinutes = 1440;
        info.CompatibilityThreshold = 1;
        info.Enabled = false;

        // Act
        var result = _sut.Validate(info);

        // Assert
        Assert.True(result.IsValid);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("   ")]
    public void Validate_ShouldReject_MissingNameOrKeywords(string? value)
    {
        // Arrange
        var info = new SearchPreferenceInsertInfo { Name = value!, Keywords = value! };

        // Act
        var result = _sut.Validate(info);

        // Assert
        Assert.Contains(result.Errors, e => e.PropertyName == nameof(info.Name));
        Assert.Contains(result.Errors, e => e.PropertyName == nameof(info.Keywords));
    }

    [Fact]
    public void Validate_ShouldReject_TooLongNameAndKeywords()
    {
        // Arrange
        var info = new SearchPreferenceInsertInfo { Name = new string('n', 101), Keywords = new string('k', 201) };

        // Act
        var result = _sut.Validate(info);

        // Assert
        Assert.Contains(result.Errors, e => e.PropertyName == nameof(info.Name));
        Assert.Contains(result.Errors, e => e.PropertyName == nameof(info.Keywords));
    }

    public static TheoryData<Action<SearchPreferenceInsertInfo>, string> InvalidOptionalFields => new()
    {
        { i => i.GeoId = "", nameof(SearchPreferenceInsertInfo.GeoId) },
        { i => i.GeoId = "12a", nameof(SearchPreferenceInsertInfo.GeoId) },
        { i => i.GeoId = new string('1', 21), nameof(SearchPreferenceInsertInfo.GeoId) },
        { i => i.Distance = 7, nameof(SearchPreferenceInsertInfo.Distance) },
        { i => i.Distance = -1, nameof(SearchPreferenceInsertInfo.Distance) },
        { i => i.ExperienceLevel = "", nameof(SearchPreferenceInsertInfo.ExperienceLevel) },
        { i => i.ExperienceLevel = "7", nameof(SearchPreferenceInsertInfo.ExperienceLevel) },
        { i => i.ExperienceLevel = "4,4", nameof(SearchPreferenceInsertInfo.ExperienceLevel) },
        { i => i.ExperienceLevel = "2,,4", nameof(SearchPreferenceInsertInfo.ExperienceLevel) },
        { i => i.RemoteFilter = "4", nameof(SearchPreferenceInsertInfo.RemoteFilter) },
        { i => i.SalaryExpectation = -1, nameof(SearchPreferenceInsertInfo.SalaryExpectation) },
        { i => i.SalaryExpectation = 10_000_001, nameof(SearchPreferenceInsertInfo.SalaryExpectation) },
        { i => i.SearchIntervalMinutes = 4, nameof(SearchPreferenceInsertInfo.SearchIntervalMinutes) },
        { i => i.SearchIntervalMinutes = 1441, nameof(SearchPreferenceInsertInfo.SearchIntervalMinutes) },
        { i => i.CompatibilityThreshold = -0.1, nameof(SearchPreferenceInsertInfo.CompatibilityThreshold) },
        { i => i.CompatibilityThreshold = 1.1, nameof(SearchPreferenceInsertInfo.CompatibilityThreshold) },
        { i => i.CompatibilityThreshold = double.NaN, nameof(SearchPreferenceInsertInfo.CompatibilityThreshold) }
    };

    [Theory]
    [MemberData(nameof(InvalidOptionalFields))]
    public void Validate_ShouldReject_InvalidOptionalField(Action<SearchPreferenceInsertInfo> change, string field)
    {
        // Arrange
        var info = Valid();
        change(info);

        // Act
        var result = _sut.Validate(info);

        // Assert
        var error = Assert.Single(result.Errors);
        Assert.Equal(field, error.PropertyName);
    }

    [Fact]
    public async Task ValidateOrThrowAsync_ShouldThrowAppValidationException_WithCamelCaseFields()
    {
        // Arrange
        var info = Valid();
        info.Name = "";
        info.SearchIntervalMinutes = 1;

        // Act
        var exception = await Assert.ThrowsAsync<AppValidationException>(() => _sut.ValidateOrThrowAsync(info));

        // Assert
        Assert.Equal(["name", "searchIntervalMinutes"], exception.Errors.Keys.Order());
    }

    [Fact]
    public async Task ValidateOrThrowAsync_ShouldNotThrow_WhenValid()
    {
        var exception = await Record.ExceptionAsync(() => _sut.ValidateOrThrowAsync(Valid()));

        Assert.Null(exception);
    }

    [Theory]
    [InlineData("4, 2", "2,4")]
    [InlineData("3", "3")]
    [InlineData("3,1,2", "1,2,3")]
    public void NormalizeCodeList_ShouldSortAndTrim(string value, string expected)
    {
        Assert.Equal(expected, SearchPreferenceInsertInfoValidator.NormalizeCodeList(value));
    }
}
