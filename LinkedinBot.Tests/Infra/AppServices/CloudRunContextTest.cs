using LinkedinBot.Domain.Saas.Models;
using LinkedinBot.DTO.LinkedInSessions;
using LinkedinBot.DTO.Models;
using LinkedinBot.Infra.Saas.AppServices;
using LinkedinBot.Tests.Helpers;

namespace LinkedinBot.Tests.Infra.AppServices;

public class CloudRunContextTest
{
    private readonly SearchPreference _search = new()
    {
        Keywords = "dotnet", GeoId = "1", Distance = 10, ExperienceLevel = "2,3", RemoteFilter = "2",
        SalaryExpectation = 12000, SearchIntervalMinutes = 30
    };

    [Fact]
    public void Configure_ShouldMapTheUsersSearchToTheLocalBotSettings()
    {
        // Arrange
        var sut = new CloudRunContext();

        // Act
        sut.Configure(_search, "# CV", null, null, new CloudBrowserSettings { MaxApplicationsPerRun = 3, MaxFormSteps = 8 });

        // Assert
        Assert.Equal("dotnet", sut.JobSearch.Keywords);
        Assert.Equal("2,3", sut.JobSearch.ExperienceLevel);
        Assert.Equal(12000, sut.JobSearch.SalaryExpectation);
        Assert.Equal(3, sut.JobSearch.MaxApplicationsPerRun);
        Assert.Equal(8, sut.JobSearch.MaxFormSteps);
        Assert.True(sut.JobSearch.EasyApply);
        Assert.False(sut.JobSearch.InteractivePrompt);
        Assert.Equal(string.Empty, sut.Resume.PdfPath);
        Assert.False(sut.HasCredentials);
        Assert.Equal("# CV", sut.ResumeMarkdown);
    }

    [Fact]
    public void Configure_ShouldCarryTheCredentials_ButNeverShowThemInToString()
    {
        // Arrange
        var sut = new CloudRunContext();

        // Act
        sut.Configure(_search, "# CV", new LinkedInCredentials("a@b.com", "pw"), "/tmp/x/resume.pdf", new CloudBrowserSettings());

        // Assert
        Assert.True(sut.HasCredentials);
        Assert.Equal("a@b.com", sut.LinkedIn.Email);
        Assert.Equal("/tmp/x/resume.pdf", sut.Resume.PdfPath);
        Assert.DoesNotContain("a@b.com", sut.ToString());
    }

    [Fact]
    public void Settings_ShouldThrow_BeforeConfigure()
    {
        // Act
        var exception = Record.Exception(() => new CloudRunContext().JobSearch);

        // Assert
        Assert.IsType<InvalidOperationException>(exception);
    }

    [Fact]
    public void Configure_ShouldThrow_WhenCalledTwice()
    {
        // Arrange
        var sut = new CloudRunContext();
        sut.Configure(_search, "# CV", null, null, new CloudBrowserSettings());

        // Act
        var exception = Record.Exception(() => sut.Configure(_search, "# CV", null, null, new CloudBrowserSettings()));

        // Assert
        Assert.IsType<InvalidOperationException>(exception);
    }

    [Fact]
    public void Configure_ShouldExposeTheExternalSearchLimits_AndItsDeadline()
    {
        var clock = new ManualTimeProvider();
        var sut = new CloudRunContext();

        sut.Configure(_search, "# CV", null, null, new CloudBrowserSettings(), clock.GetUtcNow().AddMinutes(24), clock);

        Assert.Equal((10, 3), (sut.MaxExternalJobs, sut.MaxExternalPages));
        Assert.True(sut.HasTimeForExternalJobs);
        clock.Advance(TimeSpan.FromMinutes(24));
        Assert.False(sut.HasTimeForExternalJobs);
    }
}
