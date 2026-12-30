using LinkedinBot.Infra.Constants;

namespace LinkedinBot.Infra.AppServices;

/// <summary>What a LinkedIn address says about the access of the browser.</summary>
public enum LinkedInPageKind
{
    Feed,
    Login,
    Verification,
    Other
}

public static class LinkedInPageClassifier
{
    /// <summary>Addresses outside LinkedIn (or invalid) are <see cref="LinkedInPageKind.Other"/>.</summary>
    public static LinkedInPageKind Classify(string? url)
    {
        if (!Uri.TryCreate(url, UriKind.Absolute, out var uri) || !IsLinkedInHost(uri.Host))
            return LinkedInPageKind.Other;

        var path = uri.AbsolutePath;
        if (IsUnder(path, Selectors.FeedPath))
            return LinkedInPageKind.Feed;
        // The login paths first: /checkpoint/lg is a login page, the rest of /checkpoint a verification.
        if (Selectors.LoginPaths.Any(p => IsUnder(path, p)))
            return LinkedInPageKind.Login;
        return IsUnder(path, Selectors.CheckpointPath) ? LinkedInPageKind.Verification : LinkedInPageKind.Other;
    }

    private static bool IsLinkedInHost(string host) =>
        host.Equals("linkedin.com", StringComparison.OrdinalIgnoreCase)
        || host.EndsWith(".linkedin.com", StringComparison.OrdinalIgnoreCase);

    private static bool IsUnder(string path, string prefix) =>
        path.Equals(prefix, StringComparison.OrdinalIgnoreCase)
        || path.StartsWith(prefix + "/", StringComparison.OrdinalIgnoreCase);
}
