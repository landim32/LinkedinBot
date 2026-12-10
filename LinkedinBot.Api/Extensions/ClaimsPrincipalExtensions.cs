using System.Globalization;
using System.Security.Claims;
using LinkedinBot.DTO.Exceptions;

namespace LinkedinBot.Api.Extensions;

public static class ClaimsPrincipalExtensions
{
    /// <summary>Logged-in user from the "sub" claim. Never take the user id from the body/query.</summary>
    public static long GetUserId(this ClaimsPrincipal principal)
    {
        var value = principal.FindFirstValue("sub");
        if (!long.TryParse(value, NumberStyles.None, CultureInfo.InvariantCulture, out var userId) || userId <= 0)
            throw new UnauthorizedException();
        return userId;
    }

    public static string? GetEmail(this ClaimsPrincipal principal) => principal.FindFirstValue("email");
}
