using LinkedinBot.Infra.AppServices;

namespace LinkedinBot.Tests.Infra.AppServices;

public class LogSafeTest
{
    private static Exception Thrown(string message, Exception? inner = null)
    {
        try { throw new InvalidOperationException(message, inner); }
        catch (Exception ex) { return ex; }
    }

    [Theory]
    [InlineData("at https://www.linkedin.com/checkpoint/challenge/abc?token=SECRET now")]
    [InlineData("navigated to \"https://linkedin.com/checkpoint#SECRET\"")]
    public void Of_ShouldRemoveTheQueryAndFragmentOfLinkedInAddresses_AlsoInInnerExceptions(string message)
    {
        // Act
        var result = LogSafe.Of(Thrown("outer", Thrown(message)));

        // Assert
        var text = result.ToString();
        Assert.DoesNotContain("SECRET", text);
        Assert.Contains("/checkpoint", text);
        Assert.Contains(nameof(InvalidOperationException), text);
    }

    [Theory]
    [InlineData("navigated to \"https://www.linkedin.com/checkpoint/challenge/CHALLENGE-ID\" now")]
    [InlineData("navigated to \"https://www.linkedin.com/checkpoint/challenge/CHALLENGE-ID?token=SECRET\" now")]
    public void Of_ShouldRemoveTheIdOfAVerification_WithAndWithoutAQuery(string message)
    {
        // Act
        var text = LogSafe.Of(Thrown(message)).ToString();

        // Assert
        Assert.DoesNotContain("CHALLENGE-ID", text);
        Assert.DoesNotContain("SECRET", text);
        Assert.Contains("\"https://www.linkedin.com/checkpoint\" now", text);
    }

    [Theory]
    [InlineData("Timeout 30000ms exceeded")]
    [InlineData("at https://www.linkedin.com/jobs/view/1/")]
    [InlineData("at https://example.com/apply?ref=1")]
    [InlineData("at https://example.com/checkpoint/challenge/1")]
    public void Of_ShouldKeepTheSameException_WhenThereIsNothingToRemove(string message)
    {
        var exception = Thrown(message);

        Assert.Same(exception, LogSafe.Of(exception));
    }

    [Theory]
    [InlineData("https://www.linkedin.com/checkpoint/x?a=1#b", "https://www.linkedin.com/checkpoint")]
    [InlineData("https://www.linkedin.com/checkpoint/challenge/CHALLENGE-ID", "https://www.linkedin.com/checkpoint")]
    [InlineData("https://www.linkedin.com/checkpoint/challenge/CHALLENGE-ID?token=1", "https://www.linkedin.com/checkpoint")]
    [InlineData("https://www.linkedin.com/jobs/view/1/", "https://www.linkedin.com/jobs/view/1/")]
    [InlineData("https://example.com/checkpoint/challenge/1", "https://example.com/checkpoint/challenge/1")]
    [InlineData("relative/page?a=1", "relative/page")]
    [InlineData(null, "")]
    public void UrlWithoutQuery_ShouldCutQueryAndFragment_AndTheIdOfAVerification(string? url, string expected) =>
        Assert.Equal(expected, LogSafe.UrlWithoutQuery(url));
}
