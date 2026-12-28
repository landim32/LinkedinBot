using LinkedinBot.Domain.Saas.Models;
using LinkedinBot.DTO.Models;
using LinkedinBot.Infra.Saas.Repositories;
using Microsoft.EntityFrameworkCore;

namespace LinkedinBot.Tests.Infra.Repositories;

public class SaasUserJobRepositoryTest : IDisposable
{
    private static readonly DateTime NOW = new(2026, 12, 11, 12, 0, 0, DateTimeKind.Utc);

    private readonly SaasTestDatabase _database = new();
    private readonly long _alice;
    private readonly long _bob;

    public SaasUserJobRepositoryTest()
    {
        _alice = _database.AddUser("alice@example.com");
        _bob = _database.AddUser("bob@example.com");
    }

    public void Dispose() => _database.Dispose();

    private static UserJob NewJob(string url, JobStatus status = JobStatus.Found, DateTime? updatedAt = null) => new()
    {
        JobUrl = url, Title = "Dev", Company = "ACME", Location = "Remote", Status = status,
        FoundAt = NOW, UpdatedAt = updatedAt ?? NOW
    };

    private static JobStatusTransition First(JobStatus status = JobStatus.Found) => new() { ToStatus = status, CreatedAt = NOW };

    private async Task<UserJob> InsertAsync(long userId, string url, JobStatus status = JobStatus.Found, DateTime? updatedAt = null)
    {
        await using var context = _database.CreateContext(userId);
        var job = NewJob(url, status, updatedAt);
        await new SaasUserJobRepository(context).InsertAsync(job, First(status));
        return job;
    }

    [Fact]
    public async Task InsertAsync_ShouldSaveTheJobAndItsFirstTransition_ForTheCurrentUser()
    {
        // Act
        var job = await InsertAsync(_alice, "https://jobs/1");

        // Assert
        await using var context = _database.CreateContext(_alice);
        var stored = context.UserJobs.AsNoTracking().Single();
        var transition = context.JobStatusTransitions.AsNoTracking().Single();
        Assert.Equal(_alice, stored.UserId);
        Assert.Equal(job.UserJobId, transition.UserJobId);
        Assert.Equal(_alice, transition.UserId);
        Assert.Null(transition.FromStatus);
    }

    [Fact]
    public async Task InsertAsync_ShouldThrow_WithoutACurrentUser()
    {
        // Arrange
        await using var context = _database.CreateContext(0);

        // Act
        var exception = await Record.ExceptionAsync(() => new SaasUserJobRepository(context).InsertAsync(NewJob("https://jobs/1"), First()));

        // Assert
        Assert.IsType<InvalidOperationException>(exception);
    }

    [Fact]
    public async Task InsertAsync_ShouldLeaveNothingPending_WhenSavingFails()
    {
        // Arrange
        await InsertAsync(_alice, "https://jobs/1");
        await using var context = _database.CreateContext(_alice);
        var repository = new SaasUserJobRepository(context);

        // Act: same URL for the same user (unique index)
        var exception = await Record.ExceptionAsync(() => repository.InsertAsync(NewJob("https://jobs/1"), First()));
        await repository.InsertAsync(NewJob("https://jobs/2"), First());

        // Assert: the context keeps working
        Assert.IsType<DbUpdateException>(exception);
        Assert.Equal(2, context.UserJobs.AsNoTracking().Count());
        Assert.Equal(2, context.JobStatusTransitions.AsNoTracking().Count());
    }

    [Fact]
    public async Task Reads_ShouldNotSeeAnotherUsersJobsNorTransitions()
    {
        // Arrange
        var bobJob = await InsertAsync(_bob, "https://jobs/1");

        // Act
        await using var context = _database.CreateContext(_alice);
        var repository = new SaasUserJobRepository(context);

        // Assert
        Assert.Null(await repository.GetByIdAsync(bobJob.UserJobId));
        Assert.Null(await repository.GetByUrlAsync("https://jobs/1"));
        Assert.Empty(await repository.ListTransitionsAsync(bobJob.UserJobId));
        Assert.Equal(0, (await repository.ListAsync([], null, 0, 10)).Total);
    }

    [Fact]
    public async Task UpdateAsync_ShouldSaveTheJobAndTheTransitionTogether()
    {
        // Arrange
        var inserted = await InsertAsync(_alice, "https://jobs/1");
        await using var context = _database.CreateContext(_alice);
        var repository = new SaasUserJobRepository(context);
        var job = (await repository.GetByIdAsync(inserted.UserJobId))!;

        // Act
        job.Status = JobStatus.Analyzed;
        await repository.UpdateAsync(job, new JobStatusTransition { FromStatus = JobStatus.Found, ToStatus = JobStatus.Analyzed, Score = 0.7, CreatedAt = NOW.AddMinutes(1) });

        // Assert
        var transitions = await repository.ListTransitionsAsync(job.UserJobId);
        Assert.Equal([JobStatus.Found, JobStatus.Analyzed], transitions.Select(t => t.ToStatus));
        Assert.All(transitions, t => Assert.Equal(_alice, t.UserId));
        await using var check = _database.CreateContext(_alice);
        Assert.Equal(JobStatus.Analyzed, check.UserJobs.AsNoTracking().Single().Status);
    }

    [Fact]
    public async Task UpdateAsync_ShouldRestoreTheJob_AndKeepTheContextUsable_WhenSavingFails()
    {
        // Arrange
        var inserted = await InsertAsync(_alice, "https://jobs/1");
        await using var context = _database.CreateContext(_alice);
        var repository = new SaasUserJobRepository(context);
        var job = (await repository.GetByIdAsync(inserted.UserJobId))!;

        // Act: a change the database refuses (search that does not exist → FK violation)
        job.Status = JobStatus.Analyzed;
        job.SearchPreferenceId = 999;
        var exception = await Record.ExceptionAsync(() =>
            repository.UpdateAsync(job, new JobStatusTransition { FromStatus = JobStatus.Found, ToStatus = JobStatus.Analyzed, CreatedAt = NOW }));

        // Assert: back to the saved values, nothing pending
        Assert.IsType<DbUpdateException>(exception);
        Assert.Equal(JobStatus.Found, job.Status);
        Assert.Null(job.SearchPreferenceId);
        Assert.False(context.ChangeTracker.HasChanges());

        // and the next change of the same job is saved normally
        job.Status = JobStatus.Failed;
        await repository.UpdateAsync(job, new JobStatusTransition { FromStatus = JobStatus.Found, ToStatus = JobStatus.Failed, CreatedAt = NOW });
        await using var check = _database.CreateContext(_alice);
        Assert.Equal(JobStatus.Failed, check.UserJobs.AsNoTracking().Single().Status);
        Assert.Equal([JobStatus.Found, JobStatus.Failed], check.JobStatusTransitions.AsNoTracking().OrderBy(t => t.JobStatusTransitionId).Select(t => t.ToStatus));
    }

    [Fact]
    public async Task UpdateAsync_ShouldRefuseAnotherUsersJob()
    {
        // Arrange
        var bobJob = await InsertAsync(_bob, "https://jobs/1");
        await using var context = _database.CreateContext(_alice);

        // Act
        bobJob.Status = JobStatus.Failed;
        var exception = await Record.ExceptionAsync(() => new SaasUserJobRepository(context).UpdateAsync(bobJob));

        // Assert
        Assert.IsType<InvalidOperationException>(exception);
        await using var check = _database.CreateContext(_bob);
        Assert.Equal(JobStatus.Found, check.UserJobs.AsNoTracking().Single().Status);
    }

    [Fact]
    public async Task ListAsync_ShouldFilter_SortByLastUpdate_AndPage()
    {
        // Arrange
        await InsertAsync(_alice, "https://jobs/1", JobStatus.ManualPending, NOW.AddMinutes(1));
        await InsertAsync(_alice, "https://jobs/2", JobStatus.Applied, NOW.AddMinutes(3));
        await InsertAsync(_alice, "https://jobs/3", JobStatus.ManualPending, NOW.AddMinutes(2));
        await InsertAsync(_alice, "https://jobs/4", JobStatus.Incompatible, NOW.AddMinutes(4));
        await using var context = _database.CreateContext(_alice);
        var repository = new SaasUserJobRepository(context);

        // Act
        var (all, allTotal) = await repository.ListAsync([], null, 0, 10);
        var (page, total) = await repository.ListAsync([JobStatus.ManualPending, JobStatus.Applied], null, 1, 1);

        // Assert
        Assert.Equal(4, allTotal);
        Assert.Equal(["https://jobs/4", "https://jobs/2", "https://jobs/3", "https://jobs/1"], all.Select(j => j.JobUrl));
        Assert.Equal(3, total);
        Assert.Equal("https://jobs/3", Assert.Single(page).JobUrl);
    }

    private static JobUnansweredQuestion Unanswered(int position) =>
        new() { Position = position, Question = $"Q{position}", FieldType = FormFieldType.Text };

    [Fact]
    public async Task UpdateAsync_ShouldSaveTheQuestionsWithTheJob_VisibleOnlyToItsOwner()
    {
        // Arrange
        var inserted = await InsertAsync(_alice, "https://jobs/1", JobStatus.AutoApply);
        await using var context = _database.CreateContext(_alice);
        var repository = new SaasUserJobRepository(context);
        var job = (await repository.GetByIdAsync(inserted.UserJobId))!;
        job.Status = JobStatus.ManualPending;
        job.PendingReasonCode = PendingReasonCode.UnrecognizedStep;

        // Act
        await repository.UpdateAsync(job, First(JobStatus.ManualPending), [Unanswered(2), Unanswered(1)]);

        // Assert
        var questions = await repository.ListUnansweredQuestionsAsync(job.UserJobId);
        Assert.Equal(["Q1", "Q2"], questions.Select(q => q.Question));
        Assert.All(questions, q => Assert.Equal(_alice, q.UserId));
        await using var bob = _database.CreateContext(_bob);
        Assert.Empty(await new SaasUserJobRepository(bob).ListUnansweredQuestionsAsync(job.UserJobId));
    }

    [Fact]
    public async Task UpdateAsync_ShouldLeaveNothingPending_WhenAQuestionCannotBeSaved()
    {
        // Arrange
        var inserted = await InsertAsync(_alice, "https://jobs/1", JobStatus.AutoApply);
        await using var context = _database.CreateContext(_alice);
        var repository = new SaasUserJobRepository(context);
        var job = (await repository.GetByIdAsync(inserted.UserJobId))!;
        job.Status = JobStatus.ManualPending;
        job.PendingStep = 2;

        // Act: two questions in the same position break the unique index
        var exception = await Record.ExceptionAsync(() =>
            repository.UpdateAsync(job, First(JobStatus.ManualPending), [Unanswered(1), Unanswered(1)]));
        var restored = (job.Status, job.PendingStep);
        job.ProcessingAttempts = 1;
        await repository.UpdateAsync(job);

        // Assert
        Assert.IsType<DbUpdateException>(exception);
        Assert.Equal((JobStatus.AutoApply, null), restored);
        Assert.Empty(await repository.ListUnansweredQuestionsAsync(job.UserJobId));
        Assert.Single(await repository.ListTransitionsAsync(job.UserJobId));
    }

    [Fact]
    public async Task UpdateAsync_ShouldSaveTheExternalApplyUrlWithTheTransition_AndRestoreItWhenSavingFails()
    {
        // Arrange
        var inserted = await InsertAsync(_alice, "https://jobs/1", JobStatus.Analyzed);
        await using var context = _database.CreateContext(_alice);
        var repository = new SaasUserJobRepository(context);
        var job = (await repository.GetByIdAsync(inserted.UserJobId))!;

        // Act: the second save fails (required title missing)
        job.Status = JobStatus.ManualPending;
        job.ExternalApplyUrl = "https://example.com/apply";
        await repository.UpdateAsync(job, new JobStatusTransition { ToStatus = JobStatus.ManualPending, CreatedAt = NOW });
        job.ExternalApplyUrl = "https://example.com/other";
        job.Title = null!;
        var exception = await Record.ExceptionAsync(() => repository.UpdateAsync(job));

        // Assert
        Assert.IsType<DbUpdateException>(exception);
        Assert.Equal("https://example.com/apply", job.ExternalApplyUrl);
        await using var reader = _database.CreateContext(_alice);
        Assert.Equal("https://example.com/apply", reader.UserJobs.AsNoTracking().Single().ExternalApplyUrl);
    }
}
