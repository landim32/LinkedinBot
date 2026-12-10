using Hangfire;
using LinkedinBot.Application;
using LinkedinBot.Domain.Saas.Repositories.Interfaces;
using LinkedinBot.Domain.Saas.Services;
using LinkedinBot.Domain.Saas.Services.Interfaces;
using LinkedinBot.DTO.Models;
using LinkedinBot.Infra.Interfaces.AppServices;
using LinkedinBot.Infra.Saas.AppServices;
using LinkedinBot.Infra.Saas.Jobs;
using LinkedinBot.Infra.Saas.Repositories;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;
using Moq;

namespace LinkedinBot.Tests.Application;

public class SaasInitializerCloudBotTest
{
    private static IConfiguration Configuration(Dictionary<string, string?>? extra = null)
    {
        var values = new Dictionary<string, string?> { ["SaasDatabase:ConnectionString"] = "Host=db" };
        foreach (var (key, value) in extra ?? [])
            values[key] = value;
        return new ConfigurationBuilder().AddInMemoryCollection(values).Build();
    }

    private static ServiceCollection SaasServices()
    {
        var services = new ServiceCollection();
        services.AddLogging();
        services.AddSingleton(Mock.Of<IJobHistoryAppService>());
        services.RegisterSaas(Configuration());
        return services;
    }

    [Fact]
    public void RegisterSaas_ShouldRegisterThePanelBotServicesAsScoped_ButNotTheDispatcherStore()
    {
        // Arrange
        var services = SaasServices();
        using var provider = services.BuildServiceProvider(new ServiceProviderOptions { ValidateScopes = true, ValidateOnBuild = true });
        using var scope = provider.CreateScope();

        // Act
        var service = scope.ServiceProvider.GetRequiredService<IBotService>();

        // Assert
        Assert.IsType<BotService>(service);
        Assert.IsType<SaasBotStateRepository>(scope.ServiceProvider.GetRequiredService<IBotStateRepository>());
        Assert.IsType<SaasBotRunRepository>(scope.ServiceProvider.GetRequiredService<IBotRunRepository>());
        // The cross-user store never reaches the API.
        Assert.Null(scope.ServiceProvider.GetService<IBotQueueStoreAppService>());
        Assert.All(
            services.Where(d => d.ServiceType == typeof(IBotService)
                || d.ServiceType == typeof(IBotStateRepository)
                || d.ServiceType == typeof(IBotRunRepository)),
            d => Assert.Equal(ServiceLifetime.Scoped, d.Lifetime));
    }

    [Fact]
    public void RegisterCloudBot_ShouldThrow_WhenRegisterSaasWasNotCalled()
    {
        // Act
        var exception = Record.Exception(() => new ServiceCollection().RegisterCloudBot(Configuration()));

        // Assert
        Assert.IsType<InvalidOperationException>(exception);
    }

    [Fact]
    public void RegisterCloudBot_ShouldRegisterTheQueueServicesJobsAndSettings()
    {
        // Arrange
        var services = SaasServices();
        services.RegisterCloudBot(Configuration(new() { ["BotQueue:WorkerCount"] = "4", ["BotQueue:RetryDelaysSeconds:0"] = "5" }));
        using var provider = services.BuildServiceProvider(new ServiceProviderOptions { ValidateScopes = true });
        using var scope = provider.CreateScope();

        // Act
        var settings = provider.GetRequiredService<IOptions<BotQueueSettings>>().Value;

        // Assert
        Assert.Equal(4, settings.WorkerCount);
        Assert.Equal([5], settings.RetryDelaysSeconds);
        Assert.IsType<SaasBotQueueStoreRepository>(scope.ServiceProvider.GetRequiredService<IBotQueueStoreAppService>());
        Assert.IsType<BotRunService>(scope.ServiceProvider.GetRequiredService<IBotRunService>());
        Assert.IsType<CloudBotRunAppService>(scope.ServiceProvider.GetRequiredService<ICloudBotRunAppService>());
        Assert.NotNull(scope.ServiceProvider.GetRequiredService<BotRunJob>());
        // The dispatcher needs the Hangfire client, whose Postgres storage connects on creation: check the registrations.
        Assert.Contains(services, d => d.ServiceType == typeof(IBotDispatchService)
            && d.ImplementationType == typeof(BotDispatchService) && d.Lifetime == ServiceLifetime.Scoped);
        Assert.Contains(services, d => d.ServiceType == typeof(DispatchDueSearchesJob) && d.Lifetime == ServiceLifetime.Scoped);
        Assert.Contains(services, d => d.ServiceType == typeof(IBackgroundJobClient));
        var queue = Assert.Single(services, d => d.ServiceType == typeof(IBotJobQueueAppService));
        Assert.Equal(typeof(HangfireBotJobQueueAppService), queue.ImplementationType);
    }

    [Fact]
    public void RegisterCloudBot_ShouldGiveEachJobScopeItsOwnUser()
    {
        // Arrange
        var services = SaasServices();
        services.RegisterCloudBot(Configuration());
        using var provider = services.BuildServiceProvider();
        using var first = provider.CreateScope();
        using var second = provider.CreateScope();

        // Act
        first.ServiceProvider.GetRequiredService<ICurrentUserContext>().SetUser(5);

        // Assert
        Assert.Equal(5, first.ServiceProvider.GetRequiredService<ICurrentUserAccessor>().UserId);
        Assert.Equal(0, second.ServiceProvider.GetRequiredService<ICurrentUserAccessor>().UserId);
    }

    [Theory]
    [InlineData("BotQueue:MaxAttempts", "0")]
    [InlineData("BotQueue:WorkerCount", "0")]
    [InlineData("BotQueue:RetryDelaysSeconds:0", "-1")]
    [InlineData("BotQueue:RunTimeoutMinutes", "0")]
    [InlineData("BotQueue:MaxDispatchPerMinute", "0")]
    [InlineData("BotQueue:HangfireSchema", "saas")]
    [InlineData("BotQueue:HangfireSchema", " ")]
    public void RegisterCloudBot_ShouldFailFast_OnInvalidSettings(string key, string value)
    {
        // Arrange
        var services = SaasServices();

        // Act
        var exception = Record.Exception(() => services.RegisterCloudBot(Configuration(new() { [key] = value })));

        // Assert
        Assert.IsType<InvalidOperationException>(exception);
    }
}
