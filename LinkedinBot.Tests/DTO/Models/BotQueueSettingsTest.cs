using LinkedinBot.DTO.Models;

namespace LinkedinBot.Tests.DTO.Models;

public class BotQueueSettingsTest
{
    [Fact]
    public void RetryDelays_ShouldUseTheDefaults_WhenNoneAreConfigured()
    {
        // Arrange
        var settings = new BotQueueSettings { MaxAttempts = 4 };

        // Act
        var delays = settings.RetryDelays();

        // Assert
        Assert.Equal([60, 300, 300], delays);
    }

    [Fact]
    public void RetryDelays_ShouldRepeatTheLastConfiguredDelay()
    {
        // Arrange
        var settings = new BotQueueSettings { MaxAttempts = 4, RetryDelaysSeconds = [10] };

        // Act
        var delays = settings.RetryDelays();

        // Assert
        Assert.Equal([10, 10, 10], delays);
    }

    [Fact]
    public void MaxRunLifetime_ShouldCoverEveryAttemptEveryDelayAndTheMargin()
    {
        // Arrange (3 attempts of 30 min, retries after 60 s and 300 s)
        var settings = new BotQueueSettings { MaxAttempts = 3, RunTimeoutMinutes = 30 };

        // Act
        var lifetime = settings.MaxRunLifetime();

        // Assert
        Assert.Equal(TimeSpan.FromMinutes(90 + BotQueueSettings.STALE_RUN_MARGIN_MINUTES) + TimeSpan.FromSeconds(360), lifetime);
    }

    [Fact]
    public void UserLockTimeout_ShouldBeTheRunTimeoutPlusTheMargin_ByDefault()
    {
        // Arrange
        var settings = new BotQueueSettings();

        // Act
        var timeout = settings.UserLockTimeout();

        // Assert
        Assert.Equal(TimeSpan.FromMinutes(35), timeout);
    }

    [Fact]
    public void UserLockTimeout_ShouldFollowTheConfiguredRunTimeout()
    {
        // Arrange
        var settings = new BotQueueSettings { RunTimeoutMinutes = 60 };

        // Act
        var timeout = settings.UserLockTimeout();

        // Assert
        Assert.Equal(TimeSpan.FromMinutes(65), timeout);
    }

    [Theory]
    [InlineData(30, 36)]
    [InlineData(60, 66)]
    public void JobInvisibilityTimeout_ShouldOutliveTheUserLock(int runTimeoutMinutes, int expectedMinutes)
    {
        // Arrange
        var settings = new BotQueueSettings { RunTimeoutMinutes = runTimeoutMinutes };

        // Act
        var timeout = settings.JobInvisibilityTimeout();

        // Assert
        Assert.Equal(TimeSpan.FromMinutes(expectedMinutes), timeout);
        Assert.True(timeout > settings.UserLockTimeout());
    }

    [Fact]
    public void MaxRunLifetime_ShouldHaveNoRetryDelays_WithASingleAttempt()
    {
        // Arrange
        var settings = new BotQueueSettings { MaxAttempts = 1, RunTimeoutMinutes = 10 };

        // Act
        var lifetime = settings.MaxRunLifetime();

        // Assert
        Assert.Equal(TimeSpan.FromMinutes(10 + BotQueueSettings.STALE_RUN_MARGIN_MINUTES), lifetime);
    }
}
