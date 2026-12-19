using LinkedinBot.Domain.Saas.Models;
using LinkedinBot.DTO.Models;
using LinkedinBot.Infra.Saas.Repositories;
using Microsoft.Extensions.Logging.Abstractions;

namespace LinkedinBot.Tests.Infra.Repositories;

public class SaasJobHistoryRepositoryTest : IDisposable
{
    private readonly SaasTestDatabase _database;
    private readonly long _alice;
    private readonly long _bob;

    public SaasJobHistoryRepositoryTest()
    {
        _database = new SaasTestDatabase();
        _alice = _database.AddUser("alice@example.com");
        _bob = _database.AddUser("bob@example.com");
    }

    public void Dispose() => _database.Dispose();

    private SaasJobHistoryRepository CreateRepository(long currentUserId) =>
        CreateRepository(_database.CreateContext(currentUserId));

    private static SaasJobHistoryRepository CreateRepository(LinkedinBot.Infra.Saas.Data.SaasDbContext context) =>
        new(context, new SaasUserJobRepository(context), NullLogger<SaasJobHistoryRepository>.Instance);

    [Fact]
    public async Task SaveJobResultAsync_ShouldThrow_WhenThereIsNoCurrentUser()
    {
        // Arrange
        var sut = CreateRepository(0);

        // Act
        var exception = await Record.ExceptionAsync(() => sut.SaveJobResultAsync(NewEntry("https://jobs/1")));

        // Assert
        Assert.IsType<InvalidOperationException>(exception);
    }

    [Fact]
    public async Task SaveJobResultAsync_ShouldSaveForTheCurrentUserAndSetTheId()
    {
        // Arrange
        var sut = CreateRepository(_alice);
        var entry = NewEntry("https://jobs/1");

        // Act
        await sut.SaveJobResultAsync(entry);

        // Assert
        Assert.True(entry.Id > 0);
        Assert.True(CreateRepository(_alice).IsJobAnalyzed("https://jobs/1"));
        Assert.False(CreateRepository(_bob).IsJobAnalyzed("https://jobs/1"));
    }

    [Fact]
    public async Task GetHistoryAsync_ShouldReturnOnlyTheCurrentUserJobsNewestFirst()
    {
        // Arrange
        var older = NewEntry("https://jobs/old");
        older.AnalyzedAt = DateTime.UtcNow.AddDays(-1);
        await CreateRepository(_alice).SaveJobResultAsync(older);
        await CreateRepository(_alice).SaveJobResultAsync(NewEntry("https://jobs/new"));
        await CreateRepository(_bob).SaveJobResultAsync(NewEntry("https://jobs/bob"));

        // Act
        var history = await CreateRepository(_alice).GetHistoryAsync();

        // Assert
        Assert.Equal(new[] { "https://jobs/new", "https://jobs/old" }, history.Select(h => h.JobUrl));
        Assert.All(history, h => Assert.Equal(nameof(ApplicationStatus.Applied), h.Status));
    }

    [Fact]
    public async Task SaveJobResultAsync_ShouldStoreTheFirstTransition_AndMapSkippedToManualPending()
    {
        // Arrange
        var entry = NewEntry("https://jobs/1");
        entry.Status = nameof(ApplicationStatus.Skipped);
        entry.Reason = "Not Easy Apply";

        // Act
        await CreateRepository(_alice).SaveJobResultAsync(entry);

        // Assert
        await using var context = _database.CreateContext(_alice);
        var job = context.UserJobs.Single();
        var transition = context.JobStatusTransitions.Single();
        Assert.Equal(JobStatus.ManualPending, job.Status);
        Assert.Null(transition.FromStatus);
        Assert.Equal(JobStatus.ManualPending, transition.ToStatus);
        Assert.Equal("Not Easy Apply", transition.Reason);
        Assert.Equal(job.UserJobId, transition.UserJobId);
        Assert.Equal(nameof(ApplicationStatus.Skipped), (await CreateRepository(_alice).GetHistoryAsync()).Single().Status);
    }

    [Theory]
    [InlineData("Applied", JobStatus.Applied)]
    [InlineData("Incompatible", JobStatus.Incompatible)]
    [InlineData("failed", JobStatus.Failed)]
    [InlineData("Skipped", JobStatus.ManualPending)]
    public void ParseStatus_ShouldMapLocalBotStatusNames(string status, JobStatus expected)
    {
        // Act
        var parsed = SaasJobHistoryRepository.ParseStatus(status);

        // Assert
        Assert.Equal(expected, parsed);
    }

    [Theory]
    [InlineData("")]
    [InlineData("Unknown")]
    [InlineData("42")]
    [InlineData("1")]
    public void ParseStatus_ShouldThrow_WhenStatusIsUnknown(string status)
    {
        // Act
        var exception = Record.Exception(() => SaasJobHistoryRepository.ParseStatus(status));

        // Assert
        Assert.IsType<ArgumentException>(exception);
    }

    [Fact]
    public void ToUserJob_ShouldTruncateTextsToTheColumnSizes()
    {
        // Arrange
        var entry = NewEntry("https://jobs/1");
        entry.Description = new string('d', UserJob.DESCRIPTION_MAX_LENGTH + 10);
        entry.Reason = new string('r', UserJob.REASON_MAX_LENGTH + 10);

        // Act
        var job = SaasJobHistoryRepository.ToUserJob(entry, _alice);

        // Assert
        Assert.Equal(_alice, job.UserId);
        Assert.Equal(UserJob.DESCRIPTION_MAX_LENGTH, job.Description!.Length);
        Assert.Equal(UserJob.REASON_MAX_LENGTH, job.Reason!.Length);
    }

    private static JobHistoryEntry NewEntry(string url) => new()
    {
        JobUrl = url,
        Title = "Dev",
        Company = "ACME",
        Location = "Remote",
        Status = nameof(ApplicationStatus.Applied),
        AnalyzedAt = DateTime.UtcNow
    };
}
