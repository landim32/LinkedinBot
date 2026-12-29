using LinkedinBot.Infra.AppServices;

namespace LinkedinBot.Tests.Infra.AppServices;

public class LinkedInPageClassifierTest
{
    [Theory]
    [InlineData("https://www.linkedin.com/feed/", LinkedInPageKind.Feed)]
    [InlineData("https://linkedin.com/feed", LinkedInPageKind.Feed)]
    [InlineData("https://www.linkedin.com/login?session_redirect=x", LinkedInPageKind.Login)]
    [InlineData("https://www.linkedin.com/uas/login", LinkedInPageKind.Login)]
    [InlineData("https://br.linkedin.com/authwall?trk=x", LinkedInPageKind.Login)]
    [InlineData("https://www.linkedin.com/signup/cold-join", LinkedInPageKind.Login)]
    [InlineData("https://www.linkedin.com/checkpoint/lg/login-submit", LinkedInPageKind.Login)]
    [InlineData("https://www.linkedin.com/checkpoint/challenge/abc", LinkedInPageKind.Verification)]
    [InlineData("https://www.linkedin.com/jobs/view/1/", LinkedInPageKind.Other)]
    [InlineData("https://www.linkedin.com/loginhelp", LinkedInPageKind.Other)]
    [InlineData("https://notlinkedin.com/login", LinkedInPageKind.Other)]
    [InlineData("https://evil.example/feed/?linkedin.com", LinkedInPageKind.Other)]
    [InlineData("not a url", LinkedInPageKind.Other)]
    [InlineData(null, LinkedInPageKind.Other)]
    public void Classify_ShouldReadTheKindFromTheAddress(string? url, LinkedInPageKind expected) =>
        Assert.Equal(expected, LinkedInPageClassifier.Classify(url));
}
