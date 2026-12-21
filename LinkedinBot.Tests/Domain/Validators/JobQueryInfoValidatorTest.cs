using LinkedinBot.Domain.Saas.Models;
using LinkedinBot.Domain.Saas.Validators;
using LinkedinBot.DTO.Jobs;

namespace LinkedinBot.Tests.Domain.Validators;

public class JobQueryInfoValidatorTest
{
    private readonly JobQueryInfoValidator _sut = new();

    [Fact]
    public void Validate_ShouldAcceptTheDefaults() =>
        Assert.True(_sut.Validate(new JobQueryInfo()).IsValid);

    [Theory]
    [InlineData(0, 20, "Page")]
    [InlineData(-1, 20, "Page")]
    [InlineData(JobQueryInfoValidator.MAX_PAGE + 1, 20, "Page")]
    [InlineData(int.MaxValue, 100, "Page")]
    [InlineData(1, 0, "PageSize")]
    [InlineData(1, JobQueryInfoValidator.MAX_PAGE_SIZE + 1, "PageSize")]
    public void Validate_ShouldRejectPagesOutOfRange(int page, int pageSize, string property)
    {
        // Act
        var result = _sut.Validate(new JobQueryInfo { Page = page, PageSize = pageSize });

        // Assert
        Assert.Contains(result.Errors, e => e.PropertyName == property);
    }

    [Fact]
    public void Validate_ShouldAcceptTheLastPage_WithoutOverflowingTheOffset()
    {
        // Act
        var result = _sut.Validate(new JobQueryInfo { Page = JobQueryInfoValidator.MAX_PAGE, PageSize = JobQueryInfoValidator.MAX_PAGE_SIZE });

        // Assert
        Assert.True(result.IsValid);
        Assert.True((long)(JobQueryInfoValidator.MAX_PAGE - 1) * JobQueryInfoValidator.MAX_PAGE_SIZE < int.MaxValue);
    }

    [Theory]
    [InlineData("Unknown")]
    [InlineData("1")]
    [InlineData("Applied,7")]
    [InlineData("Applied;Failed")]
    public void Validate_ShouldRejectUnknownStatuses(string status)
    {
        // Act
        var result = _sut.Validate(new JobQueryInfo { Status = status });

        // Assert
        Assert.Contains(result.Errors, e => e.PropertyName == nameof(JobQueryInfo.Status));
    }

    [Fact]
    public void Validate_ShouldRejectANonPositiveSearch() =>
        Assert.False(_sut.Validate(new JobQueryInfo { SearchPreferenceId = 0 }).IsValid);

    [Fact]
    public void TryParseStatuses_ShouldReadNamesCaseInsensitively_WithoutRepeats()
    {
        // Act
        var ok = JobQueryInfoValidator.TryParseStatuses(" manualpending, Applied ,MANUALPENDING,", out var statuses);

        // Assert
        Assert.True(ok);
        Assert.Equal([JobStatus.ManualPending, JobStatus.Applied], statuses);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("  ")]
    public void TryParseStatuses_ShouldMeanEveryStatus_WhenEmpty(string? value)
    {
        // Act
        var ok = JobQueryInfoValidator.TryParseStatuses(value, out var statuses);

        // Assert
        Assert.True(ok);
        Assert.Empty(statuses);
    }
}
