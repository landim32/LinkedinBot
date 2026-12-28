using LinkedinBot.Domain.Saas.Models;

namespace LinkedinBot.Tests.Domain.Models;

public class ExternalApplyUrlTest
{
    [Theory]
    [InlineData("https://careers.example.com/jobs/9?ref=li")]
    [InlineData("http://careers.example.com/apply")]
    [InlineData("https://notlinkedin.com/jobs/1")]
    public void Normalize_ShouldKeepAWebAddressOutsideLinkedIn(string url) =>
        Assert.Equal(url, ExternalApplyUrl.Normalize(url));

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("/jobs/view/1/")]
    [InlineData("not a url")]
    [InlineData("javascript:alert(1)")]
    [InlineData("mailto:hr@example.com")]
    [InlineData("about:blank")]
    [InlineData("https://linkedin.com/jobs")]
    [InlineData("https://www.LinkedIn.com/safety/go/?url=x")]
    [InlineData("https://br.linkedin.com./jobs")]
    [InlineData("https://lnkd.in/abc")]
    [InlineData("https://user:secret@example.com/")]
    public void Normalize_ShouldRefuseAnythingElse(string? url) => Assert.Null(ExternalApplyUrl.Normalize(url));

    [Fact]
    public void Normalize_ShouldRefuseALongerAddress_InsteadOfCuttingIt()
    {
        const string prefix = "https://example.com/";
        var fits = prefix + new string('a', ExternalApplyUrl.MAX_LENGTH - prefix.Length);

        Assert.Equal(fits, ExternalApplyUrl.Normalize(fits));
        Assert.Null(ExternalApplyUrl.Normalize(fits + "a"));
    }
}
