using System.IdentityModel.Tokens.Jwt;
using System.Security.Claims;
using LinkedinBot.Api.Auth;
using LinkedinBot.DTO.Exceptions;

namespace LinkedinBot.Api.Extensions;

public static class ClaimsPrincipalExtensions
{
    /// <summary>Current user id from the "sub" claim. Never take the user id from the body/query.</summary>
    public static Guid GetUserId(this ClaimsPrincipal principal)
    {
        var value = principal.FindFirstValue(JwtRegisteredClaimNames.Sub);
        if (!Guid.TryParse(value, out var userId) || userId == Guid.Empty)
            throw new UnauthorizedException();
        return userId;
    }

    /// <summary>Client the token was issued to ("web" or "extension").</summary>
    public static string GetScope(this ClaimsPrincipal principal) =>
        principal.FindFirstValue(AuthPolicies.ScopeClaim) ?? string.Empty;
}
