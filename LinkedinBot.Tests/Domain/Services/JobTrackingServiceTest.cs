using LinkedinBot.Domain.Saas.Models;
using LinkedinBot.Domain.Saas.Services;
using LinkedinBot.DTO.Models;
using LinkedinBot.Tests.Helpers;
using Microsoft.Extensions.Logging.Abstractions;

namespace LinkedinBot.Tests.Domain.Services;

public class JobTrackingServiceTest
{
    private readonly InMemoryUserJobRepository _jobs = new();
    private readonly JobTrackingService _sut;

    public JobTrackingServiceTest()
    {
        _sut = new JobTrackingService(_jobs, NullLogger<JobTrackingService>.Instance);
    }

    private static JobListing Listing(string url = "https://www.linkedin.com/jobs/view/1/") =>
        new() { JobUrl = url, Title = "Dev", Company = "ACME", Location = "Remote", Description = "desc" };

    private static CompatibilityResult Compatibility(double score = 0.8) => new()
    {
        IsCompatible = true,
        ConfidenceScore = score,
        Reasoning = "Good match.",
        KeyMatchingSkills = ["C#", ".NET"],
        MissingRequirements = []
    };

    private UserJob JobIn(JobStatus status, int attempts = 0)
    {
        var job = new UserJob { UserJobId = 42, UserId = _jobs.UserId, JobUrl = "u", Status = status, ProcessingAttempts = attempts, ConfidenceScore = 0.8 };
        _jobs.Jobs.Add(job);
        return job;
    }

    [Fact]
    public async Task TrackFoundAsync_ShouldCreateAFoundJob_WithItsFirstTransition()
    {
        // Act
        var job = await _sut.TrackFoundAsync(Listing(), searchPreferenceId: 7);

        // Assert
        Assert.Equal(JobStatus.Found, job.Status);
        Assert.Equal(7, job.SearchPreferenceId);
        Assert.Equal(UserJob.REASON_FOUND, job.Reason);
        Assert.Null(job.AnalyzedAt);
        Assert.NotEqual(default, job.FoundAt);
        var transition = Assert.Single(_jobs.Transitions);
        Assert.Null(transition.FromStatus);
        Assert.Equal(JobStatus.Found, transition.ToStatus);
    }

    [Fact]
    public async Task TrackFoundAsync_ShouldReturnTheTrackedJob_WhenTheUrlIsKnown()
    {
        // Arrange
        var first = await _sut.TrackFoundAsync(Listing(), 7);

        // Act
        var again = await _sut.TrackFoundAsync(Listing(), 8);

        // Assert
        Assert.Same(first, again);
        Assert.Single(_jobs.Jobs);
        Assert.Single(_jobs.Transitions);
    }

    [Fact]
    public async Task TrackFoundAsync_ShouldTruncateTextsToTheColumnSizes()
    {
        // Arrange
        var listing = Listing();
        listing.Title = new string('t', UserJob.TITLE_MAX_LENGTH + 5);
        listing.Description = new string('d', UserJob.DESCRIPTION_MAX_LENGTH + 5);

        // Act
        var job = await _sut.TrackFoundAsync(listing, 7);

        // Assert
        Assert.Equal(UserJob.TITLE_MAX_LENGTH, job.Title.Length);
        Assert.Equal(UserJob.DESCRIPTION_MAX_LENGTH, job.Description!.Length);
    }

    [Fact]
    public async Task RecordAnalysisAsync_ShouldStoreTheVerdictAndTheAiResult()
    {
        // Arrange
        var job = JobIn(JobStatus.Found);

        // Act
        await _sut.RecordAnalysisAsync(job, shouldApply: false, Compatibility(0.55));

        // Assert
        Assert.Equal(JobStatus.Analyzed, job.Status);
        Assert.False(job.ShouldApply);
        Assert.Equal(0.55, job.ConfidenceScore);
        Assert.Equal("Good match.", job.Reason);
        Assert.Equal("[\"C#\",\".NET\"]", job.KeyMatchingSkills);
        Assert.Null(job.MissingRequirements);
        Assert.NotNull(job.AnalyzedAt);
        var transition = Assert.Single(_jobs.Transitions);
        Assert.Equal(JobStatus.Found, transition.FromStatus);
        Assert.Equal(JobStatus.Analyzed, transition.ToStatus);
        Assert.Equal(0.55, transition.Score);
    }

    [Fact]
    public async Task RecordDecisionAsync_ShouldMoveToTheDecidedStatus()
    {
        // Arrange
        var job = JobIn(JobStatus.Analyzed);

        // Act
        await _sut.RecordDecisionAsync(job, new CloudJobDecision(CloudJobAction.Skip, JobStatus.ManualPending, UserJob.REASON_NOT_EASY_APPLY));

        // Assert
        Assert.Equal(JobStatus.ManualPending, job.Status);
        Assert.Equal(UserJob.REASON_NOT_EASY_APPLY, job.Reason);
        Assert.Equal(JobStatus.ManualPending, Assert.Single(_jobs.Transitions).ToStatus);
    }

    [Theory]
    [InlineData(JobStatus.Found)]
    [InlineData(JobStatus.AutoApply)]
    public async Task RecordDecisionAsync_ShouldThrow_WhenTheJobIsNotAnalyzed(JobStatus status)
    {
        // Arrange
        var job = JobIn(status);

        // Act
        var exception = await Record.ExceptionAsync(() =>
            _sut.RecordDecisionAsync(job, new CloudJobDecision(CloudJobAction.Apply, JobStatus.AutoApply, UserJob.REASON_AUTO_APPLY)));

        // Assert
        var invalid = Assert.IsType<InvalidJobTransitionException>(exception);
        Assert.Equal((job.UserJobId, status, JobStatus.AutoApply), (invalid.UserJobId, invalid.From, invalid.To));
        Assert.Equal(status, job.Status);
        Assert.Empty(_jobs.Transitions);
    }

    [Theory]
    [InlineData(JobStatus.Analyzed, true, JobStatus.Applied)]
    [InlineData(JobStatus.Found, false, JobStatus.ManualPending)]
    public async Task RecordApplicationAsync_ShouldThrow_WhenTheJobIsNotInAutoApply(JobStatus status, bool applied, JobStatus to)
    {
        // Arrange
        var job = JobIn(status, attempts: 1);

        // Act
        var exception = await Record.ExceptionAsync(() => _sut.RecordApplicationAsync(job, applied));

        // Assert
        var invalid = Assert.IsType<InvalidJobTransitionException>(exception);
        Assert.Equal((job.UserJobId, status, to), (invalid.UserJobId, invalid.From, invalid.To));
        Assert.Equal(status, job.Status);
        Assert.Equal(1, job.ProcessingAttempts);
        Assert.Empty(_jobs.Transitions);
    }

    [Fact]
    public async Task RecordAnalysisAsync_ShouldThrowWithoutJobData_WhenTheJobWasAlreadyAnalyzed()
    {
        // Arrange
        var job = JobIn(JobStatus.Analyzed, attempts: 1);
        job.Title = "Senior Developer";
        job.Company = "ACME";
        job.JobUrl = "https://www.linkedin.com/jobs/view/99/";

        // Act
        var exception = await Record.ExceptionAsync(() => _sut.RecordAnalysisAsync(job, true, Compatibility()));

        // Assert
        var invalid = Assert.IsType<InvalidJobTransitionException>(exception);
        Assert.Equal((job.UserJobId, JobStatus.Analyzed, JobStatus.Analyzed), (invalid.UserJobId, invalid.From, invalid.To));
        Assert.DoesNotContain(job.Title, invalid.Message);
        Assert.DoesNotContain(job.Company, invalid.Message);
        Assert.DoesNotContain("linkedin.com", invalid.Message);
        Assert.Equal(1, job.ProcessingAttempts);
        Assert.Empty(_jobs.Transitions);
    }

    [Fact]
    public async Task RecordApplicationAsync_ShouldMarkApplied_WithTheDate()
    {
        // Arrange
        var job = JobIn(JobStatus.AutoApply);

        // Act
        await _sut.RecordApplicationAsync(job, applied: true);

        // Assert
        Assert.Equal(JobStatus.Applied, job.Status);
        Assert.Equal(UserJob.REASON_APPLIED, job.Reason);
        Assert.NotNull(job.AppliedAt);
    }

    [Fact]
    public async Task RecordApplicationAsync_ShouldLeaveTheJobToTheUser_WhenTheFormCouldNotBeCompleted()
    {
        // Arrange
        var job = JobIn(JobStatus.AutoApply);

        // Act
        await _sut.RecordApplicationAsync(job, applied: false);

        // Assert
        Assert.Equal(JobStatus.ManualPending, job.Status);
        Assert.Equal(UserJob.REASON_APPLY_FAILED, job.Reason);
        Assert.Null(job.AppliedAt);
    }

    [Fact]
    public async Task RecordErrorAsync_ShouldKeepTheStatus_BeforeTheLastAttempt()
    {
        // Arrange
        var job = JobIn(JobStatus.Analyzed);

        // Act
        await _sut.RecordErrorAsync(job);

        // Assert
        Assert.Equal(JobStatus.Analyzed, job.Status);
        Assert.Equal(1, job.ProcessingAttempts);
        Assert.Empty(_jobs.Transitions);
    }

    [Fact]
    public async Task RecordErrorAsync_ShouldFailWithAFixedReason_OnTheLastAttempt()
    {
        // Arrange
        var job = JobIn(JobStatus.AutoApply, attempts: UserJob.MAX_PROCESSING_ATTEMPTS - 1);

        // Act
        await _sut.RecordErrorAsync(job);

        // Assert
        Assert.Equal(JobStatus.Failed, job.Status);
        Assert.Equal(UserJob.REASON_ERROR, job.Reason);
        Assert.Equal(UserJob.MAX_PROCESSING_ATTEMPTS, job.ProcessingAttempts);
        var transition = Assert.Single(_jobs.Transitions);
        Assert.Equal(JobStatus.AutoApply, transition.FromStatus);
        Assert.Equal(JobStatus.Failed, transition.ToStatus);
    }

    [Theory]
    [InlineData(JobStatus.Applied)]
    [InlineData(JobStatus.ManualPending)]
    [InlineData(JobStatus.Incompatible)]
    public async Task RecordErrorAsync_ShouldNotTouchADecidedJob(JobStatus status)
    {
        // Arrange
        var job = JobIn(status);

        // Act
        await _sut.RecordErrorAsync(job);

        // Assert
        Assert.Equal(status, job.Status);
        Assert.Equal(0, job.ProcessingAttempts);
    }

    [Fact]
    public async Task RecordAnalysisAsync_ShouldTruncateALongReasoning()
    {
        // Arrange
        var job = JobIn(JobStatus.Found);
        var compatibility = Compatibility();
        compatibility.Reasoning = new string('r', UserJob.AI_MESSAGE_MAX_LENGTH + 10);

        // Act
        await _sut.RecordAnalysisAsync(job, true, compatibility);

        // Assert
        Assert.Equal(UserJob.AI_MESSAGE_MAX_LENGTH, job.AiMessage!.Length);
        Assert.Equal(UserJob.REASON_MAX_LENGTH, job.Reason!.Length);
    }
}
