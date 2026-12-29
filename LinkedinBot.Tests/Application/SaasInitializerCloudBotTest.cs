using Hangfire;
using LinkedinBot.Application;
using LinkedinBot.Domain.Saas.Models;
using LinkedinBot.Domain.Services.Interfaces;
using LinkedinBot.DTO.LinkedInSessions;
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
        var values = new Dictionary<string, string?>
        {
            ["SaasDatabase:ConnectionString"] = "Host=db",
            // Required by the cloud bot (#10).
            ["Browser:Headless"] = "true",
            ["Browser:SaveDiagnostics"] = "false"
        };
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
        Assert.Contains(services, d => d.ServiceType == typeof(ILinkedInAccessService)
            && d.ImplementationType == typeof(LinkedInAccessService) && d.Lifetime == ServiceLifetime.Scoped);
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

    [Fact]
    public void CloudBotStorageOptions_ShouldRenewTheJobReservation_AndHoldTheUserLockThroughTheWholeRun()
    {
        // Arrange (defaults: 30 min per run)
        var settings = new BotQueueSettings();

        // Act
        var options = SaasInitializer.CloudBotStorageOptions(settings);

        // Assert
        Assert.True(options.UseSlidingInvisibilityTimeout);
        Assert.Equal(TimeSpan.FromMinutes(36), options.InvisibilityTimeout);
        Assert.Equal(TimeSpan.FromMinutes(35), options.DistributedLockTimeout);
        Assert.Equal("hangfire", options.SchemaName);
        Assert.True(options.PrepareSchemaIfNecessary);
    }

    [Fact]
    public void CloudBotStorageOptions_ShouldFollowTheConfiguredRunTimeoutAndSchema()
    {
        // Arrange
        var settings = new BotQueueSettings { RunTimeoutMinutes = 60, HangfireSchema = "queue" };

        // Act
        var options = SaasInitializer.CloudBotStorageOptions(settings);

        // Assert
        Assert.Equal(TimeSpan.FromMinutes(65), options.DistributedLockTimeout);
        Assert.Equal(TimeSpan.FromMinutes(66), options.InvisibilityTimeout);
        Assert.Equal("queue", options.SchemaName);
    }

    [Fact]
    public void ValidateCloudBotStorageOptions_ShouldAccept_TheOptionsBuiltFromTheSettings()
    {
        // Arrange
        var settings = new BotQueueSettings { RunTimeoutMinutes = 45 };
        var options = SaasInitializer.CloudBotStorageOptions(settings);

        // Act
        var exception = Record.Exception(() => SaasInitializer.ValidateCloudBotStorageOptions(options, settings));

        // Assert
        Assert.Null(exception);
    }

    [Fact]
    public void ValidateCloudBotStorageOptions_ShouldRefuse_WhenTheReservationIsNotRenewed()
    {
        // Arrange
        var settings = new BotQueueSettings();
        var options = SaasInitializer.CloudBotStorageOptions(settings);
        options.UseSlidingInvisibilityTimeout = false;

        // Act
        var exception = Record.Exception(() => SaasInitializer.ValidateCloudBotStorageOptions(options, settings));

        // Assert
        var invalid = Assert.IsType<InvalidOperationException>(exception);
        Assert.Contains("UseSlidingInvisibilityTimeout", invalid.Message);
    }

    [Fact]
    public void ValidateCloudBotStorageOptions_ShouldRefuse_WhenTheUserLockEndsBeforeTheRunMargin()
    {
        // Arrange (the lock is one minute short of the run timeout + 5 min)
        var settings = new BotQueueSettings { RunTimeoutMinutes = 30 };
        var options = SaasInitializer.CloudBotStorageOptions(settings);
        options.DistributedLockTimeout = TimeSpan.FromMinutes(34);

        // Act
        var exception = Record.Exception(() => SaasInitializer.ValidateCloudBotStorageOptions(options, settings));

        // Assert
        var invalid = Assert.IsType<InvalidOperationException>(exception);
        Assert.Contains("DistributedLockTimeout", invalid.Message);
    }

    [Fact]
    public void ValidateCloudBotStorageOptions_ShouldRefuse_WhenTheJobOfACrashedWorkerWouldComeBackBeforeItsUserLockExpires()
    {
        // Arrange
        var settings = new BotQueueSettings();
        var options = SaasInitializer.CloudBotStorageOptions(settings);
        options.InvisibilityTimeout = settings.UserLockTimeout();

        // Act
        var exception = Record.Exception(() => SaasInitializer.ValidateCloudBotStorageOptions(options, settings));

        // Assert
        var invalid = Assert.IsType<InvalidOperationException>(exception);
        Assert.Contains("storage InvisibilityTimeout", invalid.Message);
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

    [Theory]
    [InlineData("Browser:Headless", "false")]
    [InlineData("Browser:SaveDiagnostics", "true")]
    [InlineData("CloudBrowser:MaxConcurrentContexts", "0")]
    [InlineData("CloudBrowser:ActionTimeoutSeconds", "0")]
    [InlineData("CloudBrowser:MaxContextMinutes", "30")]
    [InlineData("CloudBrowser:MaxApplicationsPerRun", "0")]
    [InlineData("CloudBrowser:MaxFormSteps", "0")]
    [InlineData("CloudBrowser:MaxExternalJobsPerRun", "0")]
    [InlineData("CloudBrowser:MaxExternalPages", "0")]
    public void RegisterCloudBot_ShouldFailFast_OnInvalidBrowserSettings(string key, string value)
    {
        // Arrange (BotQueue:RunTimeoutMinutes defaults to 30: the watchdog must be longer)
        var services = SaasServices();

        // Act
        var exception = Record.Exception(() => services.RegisterCloudBot(Configuration(new() { [key] = value })));

        // Assert
        Assert.IsType<InvalidOperationException>(exception);
    }

    [Fact]
    public void RegisterCloudBot_ShouldFailFast_WhenTheBrowserSectionIsMissing()
    {
        // Arrange: Browser:Headless defaults to false (local Console)
        var services = SaasServices();
        var configuration = new ConfigurationBuilder()
            .AddInMemoryCollection(new Dictionary<string, string?> { ["SaasDatabase:ConnectionString"] = "Host=db" })
            .Build();

        // Act
        var exception = Record.Exception(() => services.RegisterCloudBot(configuration));

        // Assert
        Assert.IsType<InvalidOperationException>(exception);
    }

    [Fact]
    public void RegisterCloudBot_ShouldRegisterTheBrowserPoolAsSingleton_AndTheCycleAsScoped()
    {
        // Arrange
        var services = SaasServices();

        // Act
        services.RegisterCloudBot(Configuration(new() { ["CloudBrowser:MaxConcurrentContexts"] = "3" }));

        // Assert
        Assert.Contains(services, d => d.ServiceType == typeof(IBrowserPoolAppService)
            && d.ImplementationType == typeof(PlaywrightBrowserPoolAppService) && d.Lifetime == ServiceLifetime.Singleton);
        Assert.Contains(services, d => d.ServiceType == typeof(CloudBotCycleAppService) && d.Lifetime == ServiceLifetime.Scoped);
        Assert.Contains(services, d => d.ServiceType == typeof(CloudRunContext) && d.Lifetime == ServiceLifetime.Scoped);
        Assert.Contains(services, d => d.ServiceType == typeof(ICloudJobRoutingService)
            && d.ImplementationType == typeof(CloudJobRoutingService) && d.Lifetime == ServiceLifetime.Scoped);
        using var provider = services.BuildServiceProvider();
        Assert.Equal(3, provider.GetRequiredService<IOptions<CloudBrowserSettings>>().Value.MaxConcurrentContexts);
    }

    [Fact]
    public void RegisterCloudBot_ShouldResolveTheLocalLinkedInServicesWithTheRunsSettings_InsideACloudRunScope()
    {
        // Arrange: the CloudWorker's composition (local bot services first)
        var configuration = Configuration(new()
        {
            ["JobSearch:Keywords"] = "local keywords",
            ["OpenAI:ApiKey"] = "sk-test",
            ["OpenAI:Endpoint"] = "http://localhost:9/v1"
        });
        var services = new ServiceCollection();
        services.AddLogging();
        services.RegisterServices(configuration);
        services.RegisterSaas(configuration);
        services.RegisterCloudBot(configuration);
        using var provider = services.BuildServiceProvider(new ServiceProviderOptions { ValidateScopes = true });
        using var scope = provider.CreateScope();
        var search = new SearchPreference { SearchPreferenceId = 7, UserId = 5, Keywords = ".NET", SalaryExpectation = 20000 };
        var credentials = new LinkedInCredentials("user@example.com", "secret");

        // Act
        scope.ServiceProvider.GetRequiredService<CloudRunContext>()
            .Configure(search, "# Resume", credentials, "/tmp/run/resume.pdf", new CloudBrowserSettings { MaxApplicationsPerRun = 4 });

        // Assert
        var jobSearch = scope.ServiceProvider.GetRequiredService<IOptions<JobSearchSettings>>().Value;
        Assert.Equal(".NET", jobSearch.Keywords);
        Assert.Equal(20000, jobSearch.SalaryExpectation);
        Assert.Equal(4, jobSearch.MaxApplicationsPerRun);
        Assert.False(jobSearch.InteractivePrompt);
        Assert.Equal("user@example.com", scope.ServiceProvider.GetRequiredService<IOptions<LinkedInSettings>>().Value.Email);
        Assert.Equal("/tmp/run/resume.pdf", scope.ServiceProvider.GetRequiredService<IOptions<ResumeSettings>>().Value.PdfPath);
        Assert.IsType<SaasChatGptAppService>(scope.ServiceProvider.GetRequiredService<IChatGptService>());
        Assert.Single(services, d => d.ServiceType == typeof(IChatGptService));
        Assert.NotNull(scope.ServiceProvider.GetRequiredService<CloudBotCycleAppService>());
        Assert.Equal(ServiceLifetime.Transient,
            Assert.Single(services, d => d.ServiceType == typeof(IExternalApplyUrlAppService)).Lifetime);
        Assert.NotNull(scope.ServiceProvider.GetRequiredService<ILinkedInApplyAppService>());
    }

    [Fact]
    public void RegisterCloudBot_ShouldNotResolveTheLinkedInServices_OutsideACloudRunScope()
    {
        // Arrange
        var configuration = Configuration();
        var services = new ServiceCollection();
        services.AddLogging();
        services.RegisterServices(configuration);
        services.RegisterSaas(configuration);
        services.RegisterCloudBot(configuration);
        using var provider = services.BuildServiceProvider();
        using var scope = provider.CreateScope();

        // Act
        var exception = Record.Exception(() => scope.ServiceProvider.GetRequiredService<ILinkedInSearchAppService>());

        // Assert: never the local appsettings' JobSearch by mistake
        Assert.IsType<InvalidOperationException>(exception);
    }
}
