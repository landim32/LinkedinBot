using System.IdentityModel.Tokens.Jwt;
using System.Text;
using LinkedinBot.DTO.Models;
using LinkedinBot.Infra.Saas.AppServices;
using Microsoft.Extensions.Options;
using Microsoft.IdentityModel.Tokens;

namespace LinkedinBot.Tests.Infra.AppServices;

public class JwtTokenAppServiceTest
{
    private const string SECRET = "unit-test-secret-with-at-least-32-bytes!!";

    private static JwtTokenAppService CreateSut(int? expirationDays = null)
    {
        var settings = new JwtSettings { Secret = SECRET };
        if (expirationDays.HasValue)
            settings.ExpirationDays = expirationDays.Value;
        return new JwtTokenAppService(Options.Create(settings));
    }

    [Fact]
    public void Generate_ShouldIncludeUserClaims()
    {
        // Act
        var (token, _) = CreateSut().Generate(42, "ana@example.com", "Ana", [UserRoles.USER]);

        // Assert
        var jwt = new JwtSecurityTokenHandler().ReadJwtToken(token);
        Assert.Equal("42", jwt.Claims.Single(c => c.Type == "sub").Value);
        Assert.Equal("ana@example.com", jwt.Claims.Single(c => c.Type == "email").Value);
        Assert.Equal("Ana", jwt.Claims.Single(c => c.Type == "name").Value);
        Assert.Equal(UserRoles.USER, jwt.Claims.Single(c => c.Type == "role").Value);
        Assert.False(string.IsNullOrEmpty(jwt.Id));
        Assert.Equal("linkedinbot", jwt.Issuer);
        Assert.Contains("linkedinbot", jwt.Audiences);
        Assert.Equal(SecurityAlgorithms.HmacSha256, jwt.Header.Alg);
    }

    [Fact]
    public void Generate_ShouldExpireIn90DaysByDefault_AndMatchExp()
    {
        // Act
        var (token, expiresAt) = CreateSut().Generate(1, "a@example.com", "A", []);

        // Assert
        var jwt = new JwtSecurityTokenHandler().ReadJwtToken(token);
        Assert.Equal(expiresAt, jwt.ValidTo);
        Assert.Equal(DateTimeKind.Utc, expiresAt.Kind);
        Assert.InRange(expiresAt, DateTime.UtcNow.AddDays(90).AddMinutes(-1), DateTime.UtcNow.AddDays(90).AddMinutes(1));
    }

    [Fact]
    public void Generate_ShouldRespectConfiguredExpirationDays()
    {
        // Act
        var (_, expiresAt) = CreateSut(expirationDays: 1).Generate(1, "a@example.com", "A", []);

        // Assert
        Assert.InRange(expiresAt, DateTime.UtcNow.AddDays(1).AddMinutes(-1), DateTime.UtcNow.AddDays(1).AddMinutes(1));
    }

    [Fact]
    public void Generate_ShouldBeSignedWithTheSecret()
    {
        // Arrange
        var (token, _) = CreateSut().Generate(7, "a@example.com", "A", []);
        var parameters = new TokenValidationParameters
        {
            ValidIssuer = "linkedinbot",
            ValidAudience = "linkedinbot",
            IssuerSigningKey = new SymmetricSecurityKey(Encoding.UTF8.GetBytes(SECRET))
        };

        // Act
        var principal = new JwtSecurityTokenHandler { MapInboundClaims = false }.ValidateToken(token, parameters, out _);

        // Assert
        Assert.Equal("7", principal.FindFirst("sub")?.Value);
    }
}
