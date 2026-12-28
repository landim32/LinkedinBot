namespace LinkedinBot.Domain.Saas.Models;

/// <summary>
/// Which address of an external application may be stored and shown to the user. It comes from a third party, so
/// only a plain web address outside LinkedIn is accepted.
/// </summary>
public static class ExternalApplyUrl
{
    public const int MAX_LENGTH = 2048;

    private static readonly string[] LINKEDIN_HOSTS = ["linkedin.com", "lnkd.in"];

    /// <summary>The absolute address, or null when it is not acceptable (never cut to fit).</summary>
    public static string? Normalize(string? value)
    {
        if (!Uri.TryCreate(value, UriKind.Absolute, out var uri)
            || (uri.Scheme != Uri.UriSchemeHttp && uri.Scheme != Uri.UriSchemeHttps)
            || uri.UserInfo.Length > 0
            || IsLinkedInHost(uri.Host))
            return null;

        var url = uri.AbsoluteUri;
        return url.Length <= MAX_LENGTH ? url : null;
    }

    /// <summary>LinkedIn, its subdomains or its link shortener.</summary>
    public static bool IsLinkedInHost(string host)
    {
        var name = host.TrimEnd('.');
        return LINKEDIN_HOSTS.Any(h => name.Equals(h, StringComparison.OrdinalIgnoreCase)
            || name.EndsWith("." + h, StringComparison.OrdinalIgnoreCase));
    }
}
