using LinkedinBot.Domain.Saas.Models;
using LinkedinBot.Domain.Saas.Services;
using LinkedinBot.Domain.Saas.Validators;
using LinkedinBot.DTO.Exceptions;
using LinkedinBot.DTO.Jobs;
using LinkedinBot.DTO.Models;
using LinkedinBot.Tests.Helpers;

namespace LinkedinBot.Tests.Domain.Services;

public class JobServiceTest
{
    private static readonly DateTime NOW = new(2026, 12, 11, 12, 0, 0, DateTimeKind.Utc);

    private readonly InMemoryUserJobRepository _jobs = new();
    private readonly JobService _sut;

    public JobServiceTest()
    {
        _sut = new JobService(_jobs, new JobQueryInfoValidator());
    }

    private UserJob Add(long id, JobStatus status, long? searchId = 7)
    {
        var job = new UserJob
        {
            UserJobId = id, UserId = _jobs.UserId, SearchPreferenceId = searchId, JobUrl = $"https://jobs/{id}", Title = "Dev",
            Company = "ACME", Location = "Remote", Description = "desc", Status = status, Reason = "r", ConfidenceScore = 0.7,
            KeyMatchingSkills = "[\"C#\"]", MissingRequirements = "[\"Go\"", FoundAt = NOW, UpdatedAt = NOW
        };
        _jobs.Jobs.Add(job);
        return job;
    }

    [Fact]
    public async Task ListAsync_ShouldFilterByStatusAndSearch_AndPage()
    {
        // Arrange
        Add(1, JobStatus.ManualPending);
        Add(2, JobStatus.Applied);
        Add(3, JobStatus.ManualPending);
        Add(4, JobStatus.ManualPending, searchId: 8);
        Add(5, JobStatus.Incompatible);

        // Act
        var page = await _sut.ListAsync(new JobQueryInfo { Status = "manualpending,Applied", SearchPreferenceId = 7, Page = 2, PageSize = 2 });

        // Assert
        Assert.Equal(3, page.Total);
        Assert.Equal(2, page.Page);
        Assert.Equal(2, page.PageSize);
        var item = Assert.Single(page.Items);
        Assert.Equal(3, item.UserJobId);
        Assert.Equal("ManualPending", item.Status);
    }

    [Fact]
    public async Task ListAsync_ShouldMapTheJob_ReadingTheSkillsSafely()
    {
        // Arrange
        Add(1, JobStatus.Analyzed);

        // Act
        var item = Assert.Single((await _sut.ListAsync(new JobQueryInfo())).Items);

        // Assert
        Assert.Equal(["C#"], item.KeyMatchingSkills);
        Assert.Empty(item.MissingRequirements); // cut JSON reads as empty, never a 500
        Assert.Equal(0.7, item.ConfidenceScore);
        Assert.Equal(7, item.SearchPreferenceId);
    }

    [Theory]
    [InlineData(0, 20, null)]
    [InlineData(int.MaxValue, 100, null)]
    [InlineData(1, 1000, null)]
    [InlineData(1, 20, "Unknown")]
    public async Task ListAsync_ShouldThrowValidation_WhenTheQueryIsInvalid(int page, int pageSize, string? status)
    {
        // Act
        var exception = await Record.ExceptionAsync(() => _sut.ListAsync(new JobQueryInfo { Page = page, PageSize = pageSize, Status = status }));

        // Assert
        Assert.IsType<ValidationException>(exception);
    }

    [Fact]
    public async Task GetAsync_ShouldReturnTheJobWithItsTransitions()
    {
        // Arrange
        var job = Add(1, JobStatus.Analyzed);
        _jobs.Transitions.Add(new JobStatusTransition { UserJobId = 1, ToStatus = JobStatus.Found, CreatedAt = NOW });
        _jobs.Transitions.Add(new JobStatusTransition
        {
            UserJobId = 1, FromStatus = JobStatus.Found, ToStatus = JobStatus.Analyzed, Reason = "Good", Score = 0.7, CreatedAt = NOW
        });

        // Act
        var detail = await _sut.GetAsync(job.UserJobId);

        // Assert
        Assert.Equal("desc", detail.Description);
        Assert.Collection(detail.Transitions,
            t => { Assert.Null(t.FromStatus); Assert.Equal("Found", t.ToStatus); },
            t => { Assert.Equal("Found", t.FromStatus); Assert.Equal("Analyzed", t.ToStatus); Assert.Equal(0.7, t.Score); Assert.Equal("Good", t.Reason); });
    }

    [Fact]
    public async Task GetAsync_ShouldThrowNotFound_WhenTheRepositoryDoesNotSeeIt()
    {
        // Act
        var exception = await Record.ExceptionAsync(() => _sut.GetAsync(99));

        // Assert
        Assert.IsType<NotFoundException>(exception);
    }

    [Fact]
    public async Task GetAsync_ShouldReturnThePendingCauseAndTheQuestionsInFormOrder()
    {
        // Arrange
        var job = Add(1, JobStatus.ManualPending);
        job.PendingReasonCode = PendingReasonCode.AnswersRejected;
        job.PendingStep = 3;
        job.DiscardUnconfirmed = true;
        _jobs.Questions.Add(new JobUnansweredQuestion { UserJobId = 1, Position = 2, Question = "Hybrid?", FieldType = FormFieldType.SingleChoice, Options = "[\"Yes\",\"No\"]" });
        _jobs.Questions.Add(new JobUnansweredQuestion { UserJobId = 1, Position = 1, Question = "Years?", FieldType = FormFieldType.Number });

        // Act
        var detail = await _sut.GetAsync(1);
        var item = Assert.Single((await _sut.ListAsync(new JobQueryInfo())).Items);

        // Assert
        Assert.Equal(("AnswersRejected", 3, true), (detail.PendingReasonCode, detail.PendingStep, detail.DiscardUnconfirmed));
        Assert.Equal(("AnswersRejected", 3, true), (item.PendingReasonCode, item.PendingStep, item.DiscardUnconfirmed));
        Assert.Equal(["Years?", "Hybrid?"], detail.UnansweredQuestions.Select(q => q.Question));
        Assert.Equal(["Number", "SingleChoice"], detail.UnansweredQuestions.Select(q => q.FieldType));
        Assert.Empty(detail.UnansweredQuestions[0].Options);
        Assert.Equal(["Yes", "No"], detail.UnansweredQuestions[1].Options);
    }

    [Fact]
    public async Task GetAsync_ShouldOpenAnOldPendingJob_WithoutCodeOrQuestions()
    {
        // Arrange
        Add(1, JobStatus.ManualPending);

        // Act
        var detail = await _sut.GetAsync(1);

        // Assert
        Assert.Null(detail.PendingReasonCode);
        Assert.Null(detail.PendingStep);
        Assert.False(detail.DiscardUnconfirmed);
        Assert.Empty(detail.UnansweredQuestions);
    }

    [Theory]
    [InlineData("https://example.com/apply")]
    [InlineData(null)]
    public async Task ListAndGetAsync_ShouldReturnTheExternalApplyUrl(string? url)
    {
        Add(1, JobStatus.ManualPending).ExternalApplyUrl = url;

        var listed = Assert.Single((await _sut.ListAsync(new JobQueryInfo())).Items);
        var detail = await _sut.GetAsync(1);

        Assert.Equal(url, listed.ExternalApplyUrl);
        Assert.Equal(url, detail.ExternalApplyUrl);
    }
}
