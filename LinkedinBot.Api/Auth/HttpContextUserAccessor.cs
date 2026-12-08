using System.IdentityModel.Tokens.Jwt;
using LinkedinBot.Infra.Interfaces.AppServices;

namespace LinkedinBot.Api.Auth;

/// <summary>
/// Current user from the access token "sub" claim. Anonymous requests (and work outside a request)
/// get <see cref="Guid.Empty"/>, which matches no tenant data.
/// </summary>
public class HttpContextUserAccessor : ICurrentUserAccessor
{
    private readonly IHttpContextAccessor _httpContextAccessor;

    public HttpContextUserAccessor(IHttpContextAccessor httpContextAccessor)
    {
        _httpContextAccessor = httpContextAccessor;
    }

    public Guid UserId =>
        Guid.TryParse(_httpContextAccessor.HttpContext?.User.FindFirst(JwtRegisteredClaimNames.Sub)?.Value, out var id)
            ? id
            : Guid.Empty;
}
