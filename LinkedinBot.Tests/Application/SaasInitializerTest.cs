using FluentValidation;
using LinkedinBot.Application;
using LinkedinBot.Domain.Saas.Repositories.Interfaces;
using LinkedinBot.Domain.Saas.Services;
using LinkedinBot.Domain.Saas.Services.Interfaces;
using LinkedinBot.Domain.Saas.Validators;
using LinkedinBot.DTO.SearchPreferences;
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

    [Fact]
    public void RegisterSaas_ShouldRegisterTheSearchPreferenceServicesAsScoped()
    {
        // Arrange
        var services = new ServiceCollection();
        services.AddLogging();
        services.AddSingleton(Mock.Of<IJobHistoryAppService>());
        services.RegisterSaas(Configuration("Host=db"));
        using var provider = services.BuildServiceProvider(new ServiceProviderOptions { ValidateScopes = true, ValidateOnBuild = true });
        using var scope = provider.CreateScope();

        // Act
        var service = scope.ServiceProvider.GetRequiredService<ISearchPreferenceService>();

        // Assert
        Assert.IsType<SearchPreferenceService>(service);
        Assert.IsType<SaasSearchPreferenceRepository>(scope.ServiceProvider.GetRequiredService<ISearchPreferenceRepository>());
        Assert.IsType<SearchPreferenceInsertInfoValidator>(scope.ServiceProvider.GetRequiredService<IValidator<SearchPreferenceInsertInfo>>());
        Assert.All(
            services.Where(d => d.ServiceType == typeof(ISearchPreferenceService)
                || d.ServiceType == typeof(ISearchPreferenceRepository)
                || d.ServiceType == typeof(IValidator<SearchPreferenceInsertInfo>)),
            d => Assert.Equal(ServiceLifetime.Scoped, d.Lifetime));
    }
}
