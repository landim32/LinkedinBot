using FluentValidation;
using LinkedinBot.Application;
using LinkedinBot.Domain.Saas.Repositories.Interfaces;
using LinkedinBot.Domain.Saas.Services;
using LinkedinBot.Domain.Saas.Services.Interfaces;
using LinkedinBot.Domain.Saas.Validators;
using LinkedinBot.DTO.Jobs;
using LinkedinBot.DTO.LinkedInSessions;
using LinkedinBot.DTO.Resumes;
using LinkedinBot.DTO.SearchPreferences;
using LinkedinBot.Infra.Saas.AppServices;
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
    public void RegisterSaas_ShouldRegisterTheJobServicesAsScoped()
    {
        // Arrange
        var services = new ServiceCollection();
        services.AddLogging();
        services.AddSingleton(Mock.Of<IJobHistoryAppService>());
        services.RegisterSaas(Configuration("Host=db"));
        using var provider = services.BuildServiceProvider(new ServiceProviderOptions { ValidateScopes = true, ValidateOnBuild = true });
        using var scope = provider.CreateScope();

        // Act
        var service = scope.ServiceProvider.GetRequiredService<IJobService>();

        // Assert
        Assert.IsType<JobService>(service);
        Assert.IsType<JobTrackingService>(scope.ServiceProvider.GetRequiredService<IJobTrackingService>());
        Assert.IsType<SaasUserJobRepository>(scope.ServiceProvider.GetRequiredService<IUserJobRepository>());
        Assert.IsType<JobQueryInfoValidator>(scope.ServiceProvider.GetRequiredService<IValidator<JobQueryInfo>>());
        Assert.All(
            services.Where(d => d.ServiceType == typeof(IJobService)
                || d.ServiceType == typeof(IJobTrackingService)
                || d.ServiceType == typeof(IUserJobRepository)
                || d.ServiceType == typeof(IValidator<JobQueryInfo>)),
            d => Assert.Equal(ServiceLifetime.Scoped, d.Lifetime));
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

    [Fact]
    public void RegisterSaas_ShouldRegisterTheResumeServices()
    {
        // Arrange
        var services = new ServiceCollection();
        services.AddLogging();
        services.AddSingleton(Mock.Of<IJobHistoryAppService>());
        services.RegisterSaas(Configuration("Host=db"));
        using var provider = services.BuildServiceProvider(new ServiceProviderOptions { ValidateScopes = true, ValidateOnBuild = true });
        using var scope = provider.CreateScope();

        // Act
        var service = scope.ServiceProvider.GetRequiredService<IResumeService>();

        // Assert
        Assert.IsType<ResumeService>(service);
        Assert.IsType<SaasResumeRepository>(scope.ServiceProvider.GetRequiredService<IResumeRepository>());
        Assert.IsType<ResumeMarkdownUpdateInfoValidator>(scope.ServiceProvider.GetRequiredService<IValidator<ResumeMarkdownUpdateInfo>>());
        Assert.IsType<UserDataProtector>(provider.GetRequiredService<IUserDataProtector>());
        Assert.IsType<LocalFileStorageAppService>(provider.GetRequiredService<IFileStorageAppService>());
        Assert.IsType<PdfResumeTextAppService>(provider.GetRequiredService<IResumeTextAppService>());
        Assert.All(
            services.Where(d => d.ServiceType == typeof(IResumeService)
                || d.ServiceType == typeof(IResumeRepository)
                || d.ServiceType == typeof(IValidator<ResumeMarkdownUpdateInfo>)),
            d => Assert.Equal(ServiceLifetime.Scoped, d.Lifetime));
    }

    [Fact]
    public void RegisterSaas_ShouldRegisterTheLinkedInSessionServices()
    {
        // Arrange
        var services = new ServiceCollection();
        services.AddLogging();
        services.AddSingleton(Mock.Of<IJobHistoryAppService>());
        services.RegisterSaas(Configuration("Host=db"));
        using var provider = services.BuildServiceProvider(new ServiceProviderOptions { ValidateScopes = true, ValidateOnBuild = true });
        using var scope = provider.CreateScope();

        // Act
        var service = scope.ServiceProvider.GetRequiredService<ILinkedInSessionService>();

        // Assert
        Assert.IsType<LinkedInSessionService>(service);
        Assert.IsType<SaasLinkedInSessionRepository>(scope.ServiceProvider.GetRequiredService<ILinkedInSessionRepository>());
        Assert.IsType<LinkedInCredentialsInfoValidator>(scope.ServiceProvider.GetRequiredService<IValidator<LinkedInCredentialsInfo>>());
        Assert.All(
            services.Where(d => d.ServiceType == typeof(ILinkedInSessionService)
                || d.ServiceType == typeof(ILinkedInSessionRepository)
                || d.ServiceType == typeof(IValidator<LinkedInCredentialsInfo>)),
            d => Assert.Equal(ServiceLifetime.Scoped, d.Lifetime));
    }

    [Theory]
    [InlineData("0")]
    [InlineData("6")]
    public void RegisterSaasKeyEncryption_ShouldRejectAKeyLifetimeShorterThanAWeek(string days)
    {
        // Arrange
        var configuration = new ConfigurationBuilder()
            .AddInMemoryCollection(new Dictionary<string, string?> { ["DataProtection:KeyLifetimeDays"] = days })
            .Build();

        // Act
        var exception = Record.Exception(() => new ServiceCollection().RegisterSaasKeyEncryption(configuration, isDevelopment: true));

        // Assert
        Assert.IsType<InvalidOperationException>(exception);
    }

    [Fact]
    public void RegisterSaasKeyEncryption_ShouldRequireACertificate_OutsideDevelopment()
    {
        // Arrange
        var services = new ServiceCollection();

        // Act
        var exception = Record.Exception(() => services.RegisterSaasKeyEncryption(Configuration("Host=db"), isDevelopment: false));

        // Assert
        Assert.IsType<InvalidOperationException>(exception);
    }

    [Fact]
    public void RegisterSaasKeyEncryption_ShouldAllowUnencryptedKeys_OnlyInDevelopment()
    {
        // Act
        var encrypted = new ServiceCollection().RegisterSaasKeyEncryption(Configuration("Host=db"), isDevelopment: true);

        // Assert
        Assert.False(encrypted);
    }

    [Fact]
    public void RegisterSaasKeyEncryption_ShouldFail_WhenTheCertificateFileIsMissing()
    {
        // Arrange
        var configuration = new ConfigurationBuilder()
            .AddInMemoryCollection(new Dictionary<string, string?> { ["DataProtection:CertificatePath"] = "/missing/cert.pfx" })
            .Build();

        // Act
        var exception = Record.Exception(() => new ServiceCollection().RegisterSaasKeyEncryption(configuration, isDevelopment: true));

        // Assert
        Assert.IsType<InvalidOperationException>(exception);
    }
}
