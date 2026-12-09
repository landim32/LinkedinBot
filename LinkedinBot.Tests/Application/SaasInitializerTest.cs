using LinkedinBot.Application;
using LinkedinBot.Infra.Interfaces.AppServices;
using LinkedinBot.Infra.Saas.Repositories;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Moq;

namespace LinkedinBot.Tests.Application;

public class SaasInitializerTest
{
    private static IConfiguration Configuration(string? connectionString) =>
        new ConfigurationBuilder()
            .AddInMemoryCollection(new Dictionary<string, string?>
            {
                ["SaasDatabase:ConnectionString"] = connectionString
            })
            .Build();

    [Fact]
    public void RegisterSaas_ShouldThrow_WhenLocalJobHistoryIsNotRegisteredYet()
    {
        // Arrange
        var services = new ServiceCollection();

        // Act
        var exception = Record.Exception(() => services.RegisterSaas(Configuration("Host=db")));

        // Assert
        Assert.IsType<InvalidOperationException>(exception);
    }

    [Fact]
    public void RegisterSaas_ShouldThrow_WhenConnectionStringIsMissing()
    {
        // Arrange
        var services = new ServiceCollection();
        services.AddSingleton(Mock.Of<IJobHistoryAppService>());

        // Act
        var exception = Record.Exception(() => services.RegisterSaas(Configuration(null)));

        // Assert
        Assert.IsType<InvalidOperationException>(exception);
    }

    [Fact]
    public void RegisterSaas_ShouldReplaceTheLocalJobHistoryWithTheSaasOne()
    {
        // Arrange
        var services = new ServiceCollection();
        services.AddSingleton(Mock.Of<IJobHistoryAppService>());

        // Act
        services.RegisterSaas(Configuration("Host=db"));

        // Assert
        var descriptor = Assert.Single(services, d => d.ServiceType == typeof(IJobHistoryAppService));
        Assert.Equal(typeof(SaasJobHistoryRepository), descriptor.ImplementationType);
        Assert.Equal(ServiceLifetime.Scoped, descriptor.Lifetime);
    }

    [Fact]
    public void RegisterSaas_ShouldShareOneCurrentUserPerScope()
    {
        // Arrange
        var services = new ServiceCollection();
        services.AddSingleton(Mock.Of<IJobHistoryAppService>());
        services.RegisterSaas(Configuration("Host=db"));
        using var provider = services.BuildServiceProvider();
        using var scope = provider.CreateScope();
        using var otherScope = provider.CreateScope();

        // Act
        scope.ServiceProvider.GetRequiredService<ICurrentUserContext>().SetUser(5);

        // Assert
        Assert.Equal(5, scope.ServiceProvider.GetRequiredService<ICurrentUserAccessor>().UserId);
        Assert.Equal(0, otherScope.ServiceProvider.GetRequiredService<ICurrentUserAccessor>().UserId);
    }
}
