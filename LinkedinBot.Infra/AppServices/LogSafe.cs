using System.Text.RegularExpressions;

namespace LinkedinBot.Infra.AppServices;

/// <summary>
/// Keeps LinkedIn query strings, fragments and everything below /checkpoint/ out of the logs: on a verification page
/// they identify the challenge, and Playwright messages quote the address the page went to (constitution, Principle V).
/// </summary>
public static partial class LogSafe
{
    [GeneratedRegex(@"(?<address>https?://(?:[\w-]+\.)*linkedin\.com(?::\d+)?(?:/checkpoint(?=[/?#])|(?:/[^\s""'<>?#]*)?(?=[?#])))[/?#][^\s""'<>]*",
        RegexOptions.IgnoreCase)]
    private static partial Regex LinkedInAddressWithExtras();

    /// <summary>The exception itself when it quotes no such address; otherwise a copy without the extras.</summary>
    public static Exception Of(Exception exception) =>
        LinkedInAddressWithExtras().IsMatch(exception.ToString()) ? new SanitizedException(exception) : exception;

    /// <summary>The address without query string or fragment; a LinkedIn verification page only as ".../checkpoint".</summary>
    public static string UrlWithoutQuery(string? url)
    {
        if (string.IsNullOrEmpty(url))
            return string.Empty;

        return Uri.TryCreate(url, UriKind.Absolute, out var uri)
            ? Clean(uri.GetLeftPart(UriPartial.Path))
            : url.Split('?', '#')[0];
    }

    private static string Clean(string text) => LinkedInAddressWithExtras().Replace(text, "${address}");

    private sealed class SanitizedException : Exception
    {
        private readonly string? _stackTrace;

        public SanitizedException(Exception original)
            : base($"{original.GetType().Name}: {Clean(original.Message)}",
                original.InnerException is null ? null : Of(original.InnerException))
        {
            _stackTrace = original.StackTrace is null ? null : Clean(original.StackTrace);
        }

        public override string? StackTrace => _stackTrace;
    }
}
