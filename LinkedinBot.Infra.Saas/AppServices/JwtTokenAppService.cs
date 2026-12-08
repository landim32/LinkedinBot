using System.IdentityModel.Tokens.Jwt;
using System.Security.Claims;
using System.Text;
using LinkedinBot.DTO.Models;
using LinkedinBot.Infra.Interfaces.AppServices;
using Microsoft.Extensions.Options;
using Microsoft.IdentityModel.Tokens;

namespace LinkedinBot.Infra.Saas.AppServices;

/// <summary>Signs SaaS access tokens with HMAC-SHA256 (<see cref="JwtSettings"/>).</summary>
public class JwtTokenAppService : IJwtTokenAppService
{
    public const string ScopeClaim = "scope";

    private readonly JwtSettings _settings;

    public JwtTokenAppService(IOptions<JwtSettings> settings)
    {
        _settings = settings.Value;
    }

    /// <summary>Signing key; fails fast if it is missing, shorter than 32 bytes or still the example placeholder.</summary>
    public static SymmetricSecurityKey CreateSigningKey(JwtSettings settings)
    {
        var key = settings.SigningKey ?? string.Empty;
        if (key.Contains("CHANGE-ME", StringComparison.OrdinalIgnoreCase))
            throw new InvalidOperationException("Jwt:SigningKey still has the example placeholder: set a random secret.");
        var keyBytes = Encoding.UTF8.GetBytes(key);
        if (keyBytes.Length < 32)
            throw new InvalidOperationException("Jwt:SigningKey must be configured with at least 32 bytes.");
        return new SymmetricSecurityKey(keyBytes);
    }

    public (string Token, DateTime ExpiresAt) Generate(Guid userId, string email, string name, string scope)
    {
        var now = DateTime.UtcNow;
        var expiresAt = now.AddMinutes(_settings.AccessTokenMinutes);

        var claims = new[]
        {
            new Claim(JwtRegisteredClaimNames.Sub, userId.ToString()),
            new Claim(JwtRegisteredClaimNames.Email, email),
            new Claim(JwtRegisteredClaimNames.Name, name),
            new Claim(JwtRegisteredClaimNames.Jti, Guid.NewGuid().ToString()),
            new Claim(ScopeClaim, scope)
        };

        var jwt = new JwtSecurityToken(
            issuer: _settings.Issuer,
            audience: _settings.Audience,
            claims: claims,
            notBefore: now,
            expires: expiresAt,
            signingCredentials: new SigningCredentials(CreateSigningKey(_settings), SecurityAlgorithms.HmacSha256));

        return (new JwtSecurityTokenHandler().WriteToken(jwt), expiresAt);
    }
}
