using System.Globalization;
using System.IdentityModel.Tokens.Jwt;
using System.Security.Claims;
using System.Text;
using LinkedinBot.DTO.Models;
using LinkedinBot.Infra.Interfaces.AppServices;
using Microsoft.Extensions.Options;
using Microsoft.IdentityModel.Tokens;

namespace LinkedinBot.Infra.Saas.AppServices;

/// <summary>Signs the API access token with HS256 (<see cref="JwtSettings"/>, skill dotnet-auth).</summary>
public class JwtTokenAppService : IJwtTokenAppService
{
    public const string ROLE_CLAIM = "role";

    private readonly JwtSettings _settings;

    public JwtTokenAppService(IOptions<JwtSettings> settings)
    {
        _settings = settings.Value;
    }

    public (string Token, DateTime ExpiresAt) Generate(long userId, string email, string name, IEnumerable<string> roles)
    {
        var claims = new List<Claim>
        {
            new(JwtRegisteredClaimNames.Sub, userId.ToString(CultureInfo.InvariantCulture)),
            new(JwtRegisteredClaimNames.Jti, Guid.NewGuid().ToString("N")),
            new(JwtRegisteredClaimNames.Email, email),
            new(JwtRegisteredClaimNames.Name, name)
        };
        claims.AddRange(roles.Select(role => new Claim(ROLE_CLAIM, role)));

        var now = DateTime.UtcNow;
        // "exp" has a granularity of seconds: truncating makes ExpiresAt equal to the token's exp.
        var expiresAt = TruncateToSeconds(now.AddDays(_settings.ExpirationDays));

        var credentials = new SigningCredentials(
            new SymmetricSecurityKey(Encoding.UTF8.GetBytes(_settings.Secret)),
            SecurityAlgorithms.HmacSha256);

        var token = new JwtSecurityToken(
            issuer: _settings.Issuer,
            audience: _settings.Audience,
            claims: claims,
            notBefore: now,
            expires: expiresAt,
            signingCredentials: credentials);

        return (new JwtSecurityTokenHandler().WriteToken(token), expiresAt);
    }

    private static DateTime TruncateToSeconds(DateTime value) =>
        new(value.Ticks - (value.Ticks % TimeSpan.TicksPerSecond), value.Kind);
}
