using LinkedinBot.Application;
using LinkedinBot.Domain.Saas.Services.Interfaces;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using LinkedinBot.DTO.Models;

namespace LinkedinBot.Tests.Application;

public class SaasInitializerAuthTest
{
    private const string VALID_SECRET = "unit-test-secret-with-at-least-32-bytes!!";

    [Fact]
    public void ValidateJwtSettings_ShouldAcceptAValidConfiguration()
    {
        SaasInitializer.ValidateJwtSettings(new JwtSettings { Secret = VALID_SECRET });
    }

    [Theory]
    [InlineData("")]
    [InlineData("short-secret")]
    [InlineData("0123456789012345678901234567890")] // 31 bytes
    public void ValidateJwtSettings_ShouldRefuseShortSecrets(string secret)
    {
        var ex = Assert.Throws<InvalidOperationException>(() =>
            SaasInitializer.ValidateJwtSettings(new JwtSettings { Secret = secret }));
        Assert.Contains("Jwt:Secret", ex.Message);
    }

    [Fact]
    public void RegisterSaasAuth_ShouldNotStart_WithoutJwtSecret()
    {
        var configuration = new ConfigurationBuilder().Build();

        var ex = Assert.Throws<InvalidOperationException>(() => new ServiceCollection().RegisterSaasAuth(configuration));
        Assert.Contains("Jwt__Secret", ex.Message);
    }

    [Fact]
    public void RegisterSaasAuth_ShouldRegisterTheAuthService()
    {
        var configuration = new ConfigurationBuilder()
            .AddInMemoryCollection(new Dictionary<string, string?> { ["Jwt:Secret"] = VALID_SECRET })
            .Build();

        var services = new ServiceCollection().RegisterSaasAuth(configuration);

        Assert.Contains(services, d => d.ServiceType == typeof(IAuthService));
    }

    [Theory]
    [InlineData(0)]
    [InlineData(-1)]
    public void ValidateJwtSettings_ShouldRefuseNonPositiveExpiration(int days)
    {
        var ex = Assert.Throws<InvalidOperationException>(() =>
            SaasInitializer.ValidateJwtSettings(new JwtSettings { Secret = VALID_SECRET, ExpirationDays = days }));
        Assert.Contains("Jwt:ExpirationDays", ex.Message);
    }
}
