using System.Text.Json;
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
        var exception = await Record.ExceptionAsync(() => _sut.RecordApplicationAsync(job,
            new EasyApplyResult(applied ? EasyApplyOutcome.Applied : EasyApplyOutcome.UnrecognizedStep)));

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
        await _sut.RecordApplicationAsync(job, new EasyApplyResult(EasyApplyOutcome.Applied));

        // Assert
        Assert.Equal(JobStatus.Applied, job.Status);
        Assert.Equal(UserJob.REASON_APPLIED, job.Reason);
        Assert.NotNull(job.AppliedAt);
    }

    private static EasyApplyResult GaveUp(EasyApplyOutcome outcome, int step = 2, bool discarded = true,
        params FormQuestion[] questions) => new(outcome) { Step = step, DiscardConfirmed = discarded, Questions = questions };

    private static FormQuestion Question(string text, FormFieldType type = FormFieldType.Text, params string[] options) =>
        new(text, type, options);

    [Theory]
    [InlineData(EasyApplyOutcome.UnrecognizedStep, PendingReasonCode.UnrecognizedStep, UserJob.REASON_UNRECOGNIZED_STEP)]
    [InlineData(EasyApplyOutcome.AnswersRejected, PendingReasonCode.AnswersRejected, UserJob.REASON_ANSWERS_REJECTED)]
    [InlineData(EasyApplyOutcome.StepLimitReached, PendingReasonCode.StepLimitReached, UserJob.REASON_STEP_LIMIT)]
    public async Task RecordApplicationAsync_ShouldLeaveTheJobToTheUser_WithCauseAndStep(
        EasyApplyOutcome outcome, PendingReasonCode code, string reasonFormat)
    {
        // Arrange
        var job = JobIn(JobStatus.AutoApply);

        // Act
        await _sut.RecordApplicationAsync(job, GaveUp(outcome, step: 3));

        // Assert
        var reason = string.Format(reasonFormat, 3);
        Assert.Equal(JobStatus.ManualPending, job.Status);
        Assert.Equal(reason, job.Reason);
        Assert.Equal(code, job.PendingReasonCode);
        Assert.Equal(3, job.PendingStep);
        Assert.False(job.DiscardUnconfirmed);
        Assert.Null(job.AppliedAt);
        Assert.Equal(reason, Assert.Single(_jobs.Transitions).Reason);
    }

    [Fact]
    public async Task RecordApplicationAsync_ShouldWarnAboutADraft_WhenTheDiscardIsNotConfirmed()
    {
        // Arrange
        var job = JobIn(JobStatus.AutoApply);

        // Act
        await _sut.RecordApplicationAsync(job, GaveUp(EasyApplyOutcome.UnrecognizedStep, discarded: false));

        // Assert: same code, extra warning
        Assert.True(job.DiscardUnconfirmed);
        Assert.Equal(PendingReasonCode.UnrecognizedStep, job.PendingReasonCode);
        Assert.EndsWith(UserJob.DRAFT_WARNING, job.Reason);
    }

    [Fact]
    public async Task RecordApplicationAsync_ShouldAskToCheckLinkedIn_WhenTheSubmissionIsUnconfirmed()
    {
        // Arrange
        var job = JobIn(JobStatus.AutoApply);

        // Act
        await _sut.RecordApplicationAsync(job, new EasyApplyResult(EasyApplyOutcome.SubmissionUnconfirmed) { Step = 4 });

        // Assert
        Assert.Equal(JobStatus.ManualPending, job.Status);
        Assert.Equal(UserJob.REASON_SUBMISSION_UNCONFIRMED, job.Reason);
        Assert.Equal(PendingReasonCode.SubmissionUnconfirmed, job.PendingReasonCode);
        Assert.Null(job.PendingStep);
        Assert.False(job.DiscardUnconfirmed);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task RecordApplicationAsync_ShouldRetryATechnicalError_AndGiveUpOnTheThird(bool discarded)
    {
        // Arrange
        var job = JobIn(JobStatus.AutoApply);
        var error = new EasyApplyResult(EasyApplyOutcome.TechnicalError) { DiscardConfirmed = discarded };

        // Act
        await _sut.RecordApplicationAsync(job, error);
        await _sut.RecordApplicationAsync(job, error);
        var afterTwo = (job.Status, job.ProcessingAttempts, job.PendingReasonCode);
        await _sut.RecordApplicationAsync(job, error);

        // Assert
        Assert.Equal((JobStatus.AutoApply, 2, null), afterTwo);
        Assert.Equal(JobStatus.ManualPending, job.Status);
        Assert.Equal(PendingReasonCode.RepeatedTechnicalError, job.PendingReasonCode);
        Assert.StartsWith(UserJob.REASON_REPEATED_ERROR, job.Reason);
        Assert.Equal(!discarded, job.DiscardUnconfirmed);
    }

    [Fact]
    public async Task RecordApplicationAsync_ShouldStoreCleanQuestionsWithinTheLimits()
    {
        // Arrange
        var job = JobIn(JobStatus.AutoApply);
        var longText = new string('a', JobUnansweredQuestion.QUESTION_MAX_LENGTH - 1) + "😀 tail";
        var manyOptions = Enumerable.Range(0, 30).Select(i => new string('é', 300) + i).ToArray();
        var questions = new List<FormQuestion>
        {
            Question("  How\n many\0 years?  "), Question("How many years?"), Question("   "), Question(longText),
            Question("Pick", FormFieldType.Select, ["Yes", "Yes", " ", "No"]),
            Question("Big", FormFieldType.Select, manyOptions.Select((o, i) => i + o).ToArray())
        };
        questions.AddRange(Enumerable.Range(0, 30).Select(i => Question($"Q{i}")));

        // Act
        await _sut.RecordApplicationAsync(job, GaveUp(EasyApplyOutcome.UnrecognizedStep, questions: questions.ToArray()));

        // Assert
        Assert.Equal(JobUnansweredQuestion.MAX_PER_JOB, _jobs.Questions.Count);
        Assert.Equal(Enumerable.Range(1, JobUnansweredQuestion.MAX_PER_JOB), _jobs.Questions.Select(q => q.Position));
        Assert.Equal("How many years?", _jobs.Questions[0].Question);
        Assert.Equal(new string('a', JobUnansweredQuestion.QUESTION_MAX_LENGTH - 1), _jobs.Questions[1].Question);
        Assert.Equal(["Yes", "No"], JsonSerializer.Deserialize<string[]>(_jobs.Questions[2].Options!)!);
        var big = _jobs.Questions[3].Options!;
        Assert.True(big.Length <= JobUnansweredQuestion.OPTIONS_MAX_LENGTH);
        Assert.Equal(JobUnansweredQuestion.MAX_OPTIONS, JsonSerializer.Deserialize<string[]>(big)!.Length);
        Assert.Null(_jobs.Questions[0].Options);
        Assert.All(_jobs.Questions, q => Assert.Equal(job.UserJobId, q.UserJobId));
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
    public async Task RecordErrorAsync_ShouldLeaveACompatibleJobToTheUser_OnTheLastAttempt()
    {
        // Arrange
        var job = JobIn(JobStatus.AutoApply, attempts: UserJob.MAX_PROCESSING_ATTEMPTS - 1);

        // Act
        await _sut.RecordErrorAsync(job);

        // Assert
        Assert.Equal(JobStatus.ManualPending, job.Status);
        Assert.Equal(UserJob.REASON_REPEATED_ERROR, job.Reason);
        Assert.Equal(PendingReasonCode.RepeatedTechnicalError, job.PendingReasonCode);
        Assert.Equal(UserJob.MAX_PROCESSING_ATTEMPTS, job.ProcessingAttempts);
        var transition = Assert.Single(_jobs.Transitions);
        Assert.Equal(JobStatus.AutoApply, transition.FromStatus);
        Assert.Equal(JobStatus.ManualPending, transition.ToStatus);
    }

    [Theory]
    [InlineData(JobStatus.Found)]
    [InlineData(JobStatus.Analyzed)]
    public async Task RecordErrorAsync_ShouldFailAJobNotYetKnownToBeCompatible_OnTheLastAttempt(JobStatus status)
    {
        // Arrange
        var job = JobIn(status, attempts: UserJob.MAX_PROCESSING_ATTEMPTS - 1);

        // Act
        await _sut.RecordErrorAsync(job);

        // Assert
        Assert.Equal(JobStatus.Failed, job.Status);
        Assert.Equal(UserJob.REASON_ERROR, job.Reason);
        Assert.Null(job.PendingReasonCode);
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

    [Theory]
    [InlineData(JobStatus.Analyzed)]
    [InlineData(JobStatus.AutoApply)]
    public async Task RecordUnknownApplyKindAsync_ShouldOnlyCountTheAttempt_BeforeTheLastOne(JobStatus status)
    {
        var job = JobIn(status);

        await _sut.RecordUnknownApplyKindAsync(job);
        await _sut.RecordUnknownApplyKindAsync(job);

        Assert.Equal(status, job.Status);
        Assert.Equal(2, job.ProcessingAttempts);
        Assert.Empty(_jobs.Transitions);
    }

    [Theory]
    [InlineData(JobStatus.Analyzed)]
    [InlineData(JobStatus.AutoApply)]
    public async Task RecordUnknownApplyKindAsync_ShouldLeaveItToTheUser_OnTheLastAttempt(JobStatus status)
    {
        // The counter is shared with the other errors of the job.
        var job = JobIn(status, attempts: UserJob.MAX_PROCESSING_ATTEMPTS - 1);

        await _sut.RecordUnknownApplyKindAsync(job);

        Assert.Equal(JobStatus.ManualPending, job.Status);
        Assert.Equal(UserJob.REASON_APPLY_KIND_UNKNOWN, job.Reason);
        Assert.Equal(PendingReasonCode.UnknownApplyKind, job.PendingReasonCode);
        Assert.Equal(UserJob.MAX_PROCESSING_ATTEMPTS, job.ProcessingAttempts);
        Assert.Equal(UserJob.REASON_APPLY_KIND_UNKNOWN, Assert.Single(_jobs.Transitions).Reason);
    }

    [Theory]
    [InlineData(JobStatus.Found)]
    [InlineData(JobStatus.ManualPending)]
    [InlineData(JobStatus.Applied)]
    public async Task RecordUnknownApplyKindAsync_ShouldRefuseOtherStatuses(JobStatus status) =>
        await Assert.ThrowsAsync<InvalidJobTransitionException>(() => _sut.RecordUnknownApplyKindAsync(JobIn(status)));

    [Fact]
    public async Task RecordDecisionAsync_ShouldMoveAnAutoApplyJobThatIsNowExternal()
    {
        var job = JobIn(JobStatus.AutoApply);

        await _sut.RecordDecisionAsync(job, new CloudJobDecision(CloudJobAction.Skip, JobStatus.ManualPending,
            UserJob.REASON_NOT_EASY_APPLY, PendingReasonCode.ExternalApplication));

        Assert.Equal(JobStatus.ManualPending, job.Status);
        Assert.Equal(PendingReasonCode.ExternalApplication, job.PendingReasonCode);
    }

    [Fact]
    public async Task RecordDecisionAsync_ShouldRefuseAnotherChangeFromAutoApply()
    {
        var job = JobIn(JobStatus.AutoApply);

        await Assert.ThrowsAsync<InvalidJobTransitionException>(() => _sut.RecordDecisionAsync(job,
            new CloudJobDecision(CloudJobAction.Dismiss, JobStatus.Incompatible, "No.")));
    }

    [Theory]
    [InlineData("https://example.com/apply", "https://example.com/apply")]
    [InlineData("https://www.linkedin.com/jobs/view/1/", null)]
    [InlineData(null, null)]
    public async Task RecordDecisionAsync_ShouldStoreOnlyAnAcceptableExternalAddress(string? read, string? stored)
    {
        var job = JobIn(JobStatus.Analyzed);

        await _sut.RecordDecisionAsync(job, new CloudJobDecision(CloudJobAction.Skip, JobStatus.ManualPending,
            UserJob.REASON_NOT_EASY_APPLY, PendingReasonCode.ExternalApplication) { ExternalApplyUrl = read });

        Assert.Equal(JobStatus.ManualPending, job.Status);
        Assert.Equal(stored, job.ExternalApplyUrl);
    }

    [Fact]
    public async Task RecordDecisionAsync_ShouldNotStoreAnAddress_ForAJobThatIsNotExternal()
    {
        var job = JobIn(JobStatus.Analyzed);

        await _sut.RecordDecisionAsync(job, new CloudJobDecision(CloudJobAction.Apply, JobStatus.AutoApply,
            UserJob.REASON_AUTO_APPLY) { ExternalApplyUrl = "https://example.com/apply" });

        Assert.Null(job.ExternalApplyUrl);
    }

    [Fact]
    public async Task FindAsync_ShouldReturnTheTrackedJob_CuttingTheUrlLikeTrackFound()
    {
        var url = "https://www.linkedin.com/jobs/view/1/?x=" + new string('a', UserJob.JOB_URL_MAX_LENGTH);
        var tracked = await _sut.TrackFoundAsync(Listing(url), 7);

        Assert.Same(tracked, await _sut.FindAsync(url));
        Assert.Null(await _sut.FindAsync("https://www.linkedin.com/jobs/view/2/"));
    }
}
