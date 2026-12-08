using LinkedinBot.Domain.Saas.Services;
using LinkedinBot.Domain.Saas.Services.Interfaces;
using LinkedinBot.DTO.Models;
using LinkedinBot.Infra.Interfaces.AppServices;
using LinkedinBot.Infra.Saas.AppServices;
using LinkedinBot.Infra.Saas.Data;
using LinkedinBot.Infra.Saas.Repositories;
using System.Security.Cryptography.X509Certificates;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;

namespace LinkedinBot.Application;

/// <summary>
/// DI wiring for the SaaS (LinkedinBot.Api). Kept apart from <see cref="Initializer"/> so the local bot
/// (Console/Worker) is unchanged: it never calls this and never touches the SaaS database.
/// </summary>
public static class SaasInitializer
{
    /// <summary>
    /// Registers the SaaS database ("saas" schema), the tenant-filtered job history, ASP.NET Core Identity
    /// (accounts, password hashing; the host adds token providers, which need ASP.NET Core), refresh tokens, e-mail, data protection
    /// keys, the SaaS domain services and the database health check. Call after <see cref="Initializer.RegisterServices"/>: it replaces
    /// the local job history with the SaaS one. The host must register an <see cref="ICurrentUserAccessor"/>.
    /// </summary>
    public static IdentityBuilder RegisterSaas(this IServiceCollection services, IConfiguration configuration)
    {
        services.Configure<SaasDatabaseSettings>(configuration.GetSection(SaasDatabaseSettings.SectionName));
        services.Configure<EmailSettings>(configuration.GetSection(EmailSettings.SectionName));
        services.Configure<ResumeUploadSettings>(configuration.GetSection(ResumeUploadSettings.SectionName));
        services.Configure<FileStorageSettings>(configuration.GetSection(FileStorageSettings.SectionName));
        services.Configure<JwtSettings>(configuration.GetSection(JwtSettings.SectionName));
        services.Configure<WebAppSettings>(configuration.GetSection(WebAppSettings.SectionName));

        var connectionString = configuration
            .GetSection(SaasDatabaseSettings.SectionName)
            .GetValue<string>(nameof(SaasDatabaseSettings.ConnectionString));
        if (string.IsNullOrWhiteSpace(connectionString))
            throw new InvalidOperationException("SaasDatabase:ConnectionString is required by the SaaS (LinkedinBot.Api / LinkedinBot.CloudWorker).");

        services.AddDbContext<SaasDbContext>(options => options.UseNpgsql(connectionString,
            npgsql => npgsql.MigrationsHistoryTable("__EFMigrationsHistory", SaasDbContext.Schema)));

        // Last registration wins: SaaS code gets the tenant-filtered job history.
        services.AddScoped<IJobHistoryAppService, SaasJobHistoryRepository>();
        services.AddScoped<IRefreshTokenAppService, SaasRefreshTokenRepository>();
        services.AddScoped<ISearchPreferenceAppService, SaasSearchPreferenceRepository>();
        services.AddScoped<IResumeAppService, SaasResumeRepository>();
        services.AddSingleton<IFileStorageAppService, LocalFileStorageAppService>();
        services.AddSingleton<IResumeTextAppService, PdfResumeTextAppService>();
        services.AddScoped<ILinkedInSessionVault, LinkedInSessionVault>();
        services.AddSingleton<IEmailAppService, SmtpEmailAppService>();
        services.AddScoped<IUserJobAppService, SaasUserJobRepository>();
        services.AddScoped<IBotStateAppService, SaasBotStateRepository>();
        services.AddScoped<IBotRunAppService, SaasBotRunRepository>();
        services.AddScoped<IUserAccountAppService, IdentityUserAccountAppService>();
        services.AddSingleton<IJwtTokenAppService, JwtTokenAppService>();

        // Domain services (SaaS business rules)
        services.AddScoped<IAuthService, AuthService>();
        services.AddScoped<ISearchPreferenceService, SearchPreferenceService>();
        services.AddScoped<IResumeService, ResumeService>();
        services.AddScoped<ILinkedInSessionService, LinkedInSessionService>();
        services.AddScoped<IBotService, BotService>();
        services.AddScoped<IJobService, JobService>();
        services.AddScoped<IJobTrackingService, JobTrackingService>();

        // Keys that protect e-mail confirmation / password reset tokens live in the SaaS database,
        // so links survive restarts and work across API instances.
        services.AddDataProtection()
            .SetApplicationName("LinkedinBot")
            .PersistKeysToDbContext<SaasDbContext>();

        services.AddHealthChecks().AddDbContextCheck<SaasDbContext>("database");

        return services
            .AddIdentityCore<User>(options =>
            {
                options.User.RequireUniqueEmail = true;
                options.SignIn.RequireConfirmedEmail = true;
                options.Password.RequiredLength = 8;
                options.Password.RequireNonAlphanumeric = false;
                options.Lockout.AllowedForNewUsers = true;
                options.Lockout.MaxFailedAccessAttempts = 5;
                options.Lockout.DefaultLockoutTimeSpan = TimeSpan.FromMinutes(15);
            })
            .AddEntityFrameworkStores<SaasDbContext>();
    }

    /// <summary>
    /// Data Protection keys (stored in the SaaS database) encrypt the users' LinkedIn sessions, so the keys
    /// themselves are encrypted with the certificate DataProtection:CertificatePath (otherwise a database dump
    /// would hold both keys and ciphertext). Every host that reads sessions (Api, CloudWorker) must use the
    /// same certificate. Outside Development the certificate is required.
    /// </summary>
    /// <returns>False when running unencrypted (Development without a certificate): the host should warn.</returns>
    public static bool AddSaasKeyEncryption(this IServiceCollection services, IConfiguration configuration, bool isDevelopment)
    {
        var dataProtection = services.AddDataProtection()
            .SetDefaultKeyLifetime(TimeSpan.FromDays(configuration.GetValue("DataProtection:KeyLifetimeDays", 90)));

        var certificatePath = configuration["DataProtection:CertificatePath"];
        if (!string.IsNullOrWhiteSpace(certificatePath))
        {
            dataProtection.ProtectKeysWithCertificate(
                new X509Certificate2(certificatePath, configuration["DataProtection:CertificatePassword"]));
            return true;
        }

        if (!isDevelopment)
            throw new InvalidOperationException(
                "DataProtection:CertificatePath is required outside Development: it encrypts the keys that protect " +
                "users' LinkedIn sessions. See README (SaaS API > LinkedIn session).");
        return false;
    }

    /// <summary>
    /// Cloud bot queue (LinkedinBot.CloudWorker only): cross-tenant scheduling store, dispatcher and run
    /// executor, browser pool (Playwright) and bot runner. The host registers the job queue
    /// (<see cref="IBotJobQueueAppService"/>, Hangfire) and the <see cref="ICurrentUserAccessor"/> of each job.
    /// </summary>
    public static IServiceCollection RegisterCloudBot(this IServiceCollection services, IConfiguration configuration)
    {
        services.Configure<BotQueueSettings>(configuration.GetSection(BotQueueSettings.SectionName));
        services.Configure<CloudBrowserSettings>(configuration.GetSection(CloudBrowserSettings.SectionName));
        services.AddScoped<IBotQueueStoreAppService, SaasBotQueueStoreRepository>();
        services.AddScoped<IBotDispatchService, BotDispatchService>();
        services.AddScoped<IBotRunService, BotRunService>();

        // One shared browser per worker, one isolated context per run; the bot cycle itself.
        services.AddSingleton<IBrowserPoolAppService, PlaywrightBrowserPoolAppService>();
        services.AddScoped<ICloudBotRunAppService, CloudBotRunAppService>();
        return services;
    }
}
