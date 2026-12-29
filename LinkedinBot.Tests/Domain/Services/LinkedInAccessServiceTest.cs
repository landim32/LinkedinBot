using LinkedinBot.Domain.Saas.Models;
using LinkedinBot.Domain.Saas.Repositories.Interfaces;
using LinkedinBot.Domain.Saas.Services;
using LinkedinBot.DTO.Models;
using LinkedinBot.Infra.Interfaces.AppServices;
using Microsoft.Extensions.Logging.Abstractions;
using Moq;

namespace LinkedinBot.Tests.Domain.Services;

public class LinkedInAccessServiceTest
{
    private static readonly LinkedInSessionVersion VERSION = new(3, new DateTime(2026, 12, 28));

    private readonly Mock<IBotStateRepository> _states = new();

    private LinkedInAccessService CreateSut() =>
        new(_states.Object, Mock.Of<ICurrentUserAccessor>(), NullLogger<LinkedInAccessService>.Instance);

    [Theory]
    [InlineData(LinkedInAccess.SessionExpired, BotRun.REASON_SESSION_EXPIRED)]
    [InlineData(LinkedInAccess.VerificationRequired, BotRun.REASON_VERIFICATION_REQUIRED)]
    [InlineData(LinkedInAccess.LoginRefused, BotRun.REASON_LOGIN_REFUSED)]
    public async Task ReportAsync_ShouldRecordTheLossAtOnce(LinkedInAccess access, string reason)
    {
        Assert.Equal(reason, await CreateSut().ReportAsync(access, VERSION));

        _states.Verify(s => s.TryRecordAccessLostAsync(VERSION, access, It.IsAny<DateTime>()), Times.Once);
    }

    [Theory]
    [InlineData(false, BotRun.REASON_ACCESS_UNCONFIRMED)]
    [InlineData(true, BotRun.REASON_ACCESS_UNCONFIRMED_PAUSED)]
    public async Task ReportAsync_ShouldCountAnUnconfirmedAccess_AndSayWhetherItStopped(bool stopped, string reason)
    {
        _states.Setup(s => s.RecordUnconfirmedAsync(VERSION, 3, It.IsAny<DateTime>(), It.IsAny<DateTime>())).ReturnsAsync(stopped);

        Assert.Equal(reason, await CreateSut().ReportAsync(LinkedInAccess.Unconfirmed, VERSION));
    }

    [Fact]
    public async Task ReportAsync_ShouldHoldTheNextRunFor30Minutes_WhenUnconfirmed()
    {
        // Arrange
        DateTime now = default, retryAt = default;
        _states.Setup(s => s.RecordUnconfirmedAsync(VERSION, 3, It.IsAny<DateTime>(), It.IsAny<DateTime>()))
            .Callback((LinkedInSessionVersion _, int _, DateTime n, DateTime r) => (now, retryAt) = (n, r))
            .ReturnsAsync(false);

        // Act
        await CreateSut().ReportAsync(LinkedInAccess.Unconfirmed, VERSION);

        // Assert
        Assert.Equal(DateTime.UtcNow, now, TimeSpan.FromMinutes(1));
        Assert.Equal(TimeSpan.FromMinutes(30), retryAt - now);
    }

    [Fact]
    public async Task ReportAsync_ShouldEndTheUnconfirmedCount_WhenConfirmed()
    {
        Assert.Null(await CreateSut().ReportAsync(LinkedInAccess.Confirmed, VERSION));

        _states.Verify(s => s.ResetUnconfirmedAsync(), Times.Once);
    }

    [Fact]
    public async Task ReportAsync_ShouldRecordNothing_WithoutASession()
    {
        Assert.Equal(BotRun.REASON_SESSION_EXPIRED, await CreateSut().ReportAsync(LinkedInAccess.SessionExpired, null));

        _states.VerifyNoOtherCalls();
    }
}
