using System.Security.Cryptography.X509Certificates;
using System.Text;
using FluentValidation;
using Hangfire;
using Hangfire.PostgreSql;
using LinkedinBot.Domain.Saas.Repositories.Interfaces;
using LinkedinBot.Domain.Saas.Services;
using LinkedinBot.Domain.Saas.Services.Interfaces;
using LinkedinBot.Domain.Saas.Validators;
using LinkedinBot.Domain.Services.Interfaces;
using LinkedinBot.DTO.Jobs;
using LinkedinBot.DTO.LinkedInSessions;
using LinkedinBot.DTO.Models;
using LinkedinBot.DTO.Resumes;
using LinkedinBot.DTO.SearchPreferences;
using LinkedinBot.Infra.Interfaces.AppServices;
using LinkedinBot.Infra.Saas.AppServices;
using LinkedinBot.Infra.Saas.Data;
using LinkedinBot.Infra.Saas.Jobs;
using LinkedinBot.Infra.Saas.Repositories;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.AspNetCore.DataProtection.KeyManagement;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Options;

namespace LinkedinBot.Application;

/// <summary>
/// DI wiring for the SaaS (LinkedinBot.Api). Kept apart from <see cref="Initializer"/> so the local bot
/// (Console/Worker) is unchanged: it never calls this and never touches the SaaS database.
/// </summary>
public static class SaasInitializer
{
    /// <summary>
    /// Registers the SaaS database ("saas" schema), the scoped current user, the per-user job history, the
    /// per-user search preferences (repository, validator and service), the resume (repository, validator, service,
    /// file storage, PDF/AI conversion and the encryption at rest), the LinkedIn session (repository, validator and
    /// service) and the database health check. Must run after <see cref="Initializer.RegisterServices"/>: it replaces the local
    /// job history with the SaaS one and throws if the local one is not registered yet.
    /// </summary>
    public static IServiceCollection RegisterSaas(this IServiceCollection services, IConfiguration configuration)
    {
        if (!services.Any(d => d.ServiceType == typeof(IJobHistoryAppService)))
            throw new InvalidOperationException(
                "RegisterSaas() must be called after RegisterServices(): it replaces the local job history.");

        var section = configuration.GetSection(SaasDatabaseSettings.SectionName);
        services.Configure<SaasDatabaseSettings>(section);

        var connectionString = section.GetValue<string>(nameof(SaasDatabaseSettings.ConnectionString));
        if (string.IsNullOrWhiteSpace(connectionString))
            throw new InvalidOperationException("SaasDatabase:ConnectionString is required by the SaaS (LinkedinBot.Api).");

        services.AddDbContext<SaasDbContext>(options => options.UseNpgsql(connectionString,
            npgsql => npgsql.MigrationsHistoryTable("__EFMigrationsHistory", SaasDbContext.Schema)));

        // Current user of the scope: set by the host (API: JWT "sub"; background job: its payload).
        services.AddScoped<CurrentUserContext>();
        services.AddScoped<ICurrentUserContext>(sp => sp.GetRequiredService<CurrentUserContext>());
        services.AddScoped<ICurrentUserAccessor>(sp => sp.GetRequiredService<CurrentUserContext>());

        // The SaaS uses only the per-user job history: drop the local bot's provider explicitly.
        services.RemoveAll<IJobHistoryAppService>();
        services.AddScoped<IJobHistoryAppService, SaasJobHistoryRepository>();

        // Per-user job searches (replace the local bot's "JobSearch" section in the SaaS).
        services.AddScoped<ISearchPreferenceRepository, SaasSearchPreferenceRepository>();
        services.AddScoped<IValidator<SearchPreferenceInsertInfo>, SearchPreferenceInsertInfoValidator>();
        services.AddScoped<ISearchPreferenceService, SearchPreferenceService>();

        // Resume (#7): PDF upload, text extraction, AI Markdown; content encrypted at rest per user.
        services.Configure<ResumeUploadSettings>(configuration.GetSection(ResumeUploadSettings.SectionName));
        services.Configure<FileStorageSettings>(configuration.GetSection(FileStorageSettings.SectionName));
        services.AddScoped<IResumeRepository, SaasResumeRepository>();
        services.AddScoped<IValidator<ResumeMarkdownUpdateInfo>, ResumeMarkdownUpdateInfoValidator>();
        services.AddScoped<IResumeService, ResumeService>();
        services.AddSingleton<IFileStorageAppService, LocalFileStorageAppService>();
        services.AddSingleton<IResumeTextAppService, PdfResumeTextAppService>();
        services.AddSaasDataProtection();

        // LinkedIn session of the cloud bot (#8): storage state / credentials encrypted per user.
        services.AddScoped<ILinkedInSessionRepository, SaasLinkedInSessionRepository>();
        services.AddScoped<IValidator<LinkedInCredentialsInfo>, LinkedInCredentialsInfoValidator>();
        services.AddScoped<ILinkedInSessionService, LinkedInSessionService>();

        // Cloud bot (#9) as seen from the panel: pause switch and the user's runs.
        services.AddScoped<IBotStateRepository, SaasBotStateRepository>();
        services.AddScoped<IBotRunRepository, SaasBotRunRepository>();
        services.AddScoped<IBotService, BotService>();

        // Jobs and their status flow (issue #11): the panel reads them, the cloud bot moves them.
        services.AddScoped<IUserJobRepository, SaasUserJobRepository>();
        services.AddScoped<IValidator<JobQueryInfo>, JobQueryInfoValidator>();
        services.AddScoped<IJobService, JobService>();
        services.AddScoped<IJobTrackingService, JobTrackingService>();

        services.AddHealthChecks().AddDbContextCheck<SaasDbContext>("database");

        return services;
    }

    /// <summary>
    /// Cloud bot queue (LinkedinBot.CloudWorker only; must run after <see cref="Initializer.RegisterServices"/> and
    /// <see cref="RegisterSaas"/>): <see cref="BotQueueSettings"/>, <see cref="CloudBrowserSettings"/> and the
    /// Browser section (validated here, fail fast), the dispatcher's cross-user store, the dispatcher and run services,
    /// the browser pool and the bot cycle, the Hangfire jobs and client with Postgres storage (schema
    /// BotQueue:HangfireSchema of the SaaS database) and the retry / dead-letter policy. The host only adds the Hangfire
    /// server (<c>AddHangfireServer</c>). Each job runs in its own DI scope and sets its user on the scoped
    /// <see cref="ICurrentUserContext"/> registered by RegisterSaas; each bot cycle runs in a further scope whose
    /// <see cref="CloudRunContext"/> feeds the user's settings to the local LinkedIn services.
    /// </summary>
    public static IServiceCollection RegisterCloudBot(this IServiceCollection services, IConfiguration configuration)
    {
        if (!services.Any(d => d.ServiceType == typeof(SaasDbContext)))
            throw new InvalidOperationException("RegisterCloudBot() must be called after RegisterSaas().");

        var section = configuration.GetSection(BotQueueSettings.SectionName);
        var settings = section.Get<BotQueueSettings>() ?? new BotQueueSettings();
        ValidateBotQueueSettings(settings);
        services.Configure<BotQueueSettings>(section);

        var browserSection = configuration.GetSection(CloudBrowserSettings.SectionName);
        ValidateCloudBrowserSettings(
            browserSection.Get<CloudBrowserSettings>() ?? new CloudBrowserSettings(),
            configuration.GetSection(BrowserSettings.SectionName).Get<BrowserSettings>() ?? new BrowserSettings(),
            settings);
        services.Configure<CloudBrowserSettings>(browserSection);

        var connectionString = configuration
            .GetSection(SaasDatabaseSettings.SectionName)
            .GetValue<string>(nameof(SaasDatabaseSettings.ConnectionString));

        services.AddScoped<IBotQueueStoreAppService, SaasBotQueueStoreRepository>();
        services.AddScoped<IBotDispatchService, BotDispatchService>();
        services.AddScoped<IBotRunService, BotRunService>();
        services.AddScoped<ILinkedInAccessService, LinkedInAccessService>();

        // The bot cycle (#10): one shared browser per instance, one isolated context per run.
        services.AddSingleton<IBrowserPoolAppService, PlaywrightBrowserPoolAppService>();
        services.AddScoped<ICloudBotRunAppService, CloudBotRunAppService>();
        services.AddScoped<CloudBotCycleAppService>();
        services.AddScoped<ICloudJobRoutingService, CloudJobRoutingService>();
        AddCloudRunSettings(services);

        services.AddScoped<BotRunJob>();
        services.AddScoped<DispatchDueSearchesJob>();
        services.AddSingleton<IBotJobQueueAppService, HangfireBotJobQueueAppService>();

        var storageOptions = CloudBotStorageOptions(settings);
        ValidateCloudBotStorageOptions(storageOptions, settings);

        services.AddHangfire(config => config
            .SetDataCompatibilityLevel(CompatibilityLevel.Version_180)
            .UseSimpleAssemblyNameTypeSerializer()
            .UseRecommendedSerializerSettings()
            // Retries of bot runs; after the last one the job stays in "Failed" (dead-letter). The dispatcher job
            // overrides it with its own [AutomaticRetry(Attempts = 0)].
            .UseFilter(new AutomaticRetryAttribute
            {
                Attempts = settings.MaxAttempts - 1,
                DelaysInSeconds = settings.RetryDelays(),
                OnAttemptsExceeded = AttemptsExceededAction.Fail
            })
            .UsePostgreSqlStorage(
                options => options.UseNpgsqlConnection(connectionString),
                storageOptions));

        return services;
    }

    /// <summary>
    /// Hangfire's Postgres storage options for the bot queue. Two timeouts decide whether a user can ever have two
    /// runs at the same time, so neither keeps the library default (30 min / 10 min):
    /// <list type="bullet">
    /// <item>The job reservation (<c>InvisibilityTimeout</c>) is sliding: the server renews it in the background while
    /// the job runs, so a run of any length is not handed to a second worker. If the worker dies, the job comes back
    /// only after the user lock it left behind has expired (<see cref="BotQueueSettings.JobInvisibilityTimeout"/>);
    /// any sooner and the retries would be wasted on that lock. (The renewal does not work with
    /// <c>IsLightweightServer</c>; the CloudWorker uses the full server.)</item>
    /// <item>The per-user lock (<c>DistributedLockTimeout</c>) is <b>not</b> renewed: it expires that long after it was
    /// taken, and whoever asks for it next removes it. It therefore has to outlive the longest run
    /// (<see cref="BotQueueSettings.UserLockTimeout"/>). It is global to the storage, so it also applies to the
    /// dispatcher's <c>[DisableConcurrentExecution]</c> lock.</item>
    /// </list>
    /// </summary>
    public static PostgreSqlStorageOptions CloudBotStorageOptions(BotQueueSettings settings) => new()
    {
        SchemaName = settings.HangfireSchema,
        PrepareSchemaIfNecessary = true,
        UseSlidingInvisibilityTimeout = true,
        InvisibilityTimeout = settings.JobInvisibilityTimeout(),
        DistributedLockTimeout = settings.UserLockTimeout()
    };

    /// <summary>
    /// Fail fast when the queue storage could run the same user twice: the job reservation must be renewed and
    /// outlive the user lock, and the user lock must outlive the longest run (see <see cref="CloudBotStorageOptions"/>).
    /// </summary>
    public static void ValidateCloudBotStorageOptions(PostgreSqlStorageOptions options, BotQueueSettings settings)
    {
        if (!options.UseSlidingInvisibilityTimeout)
            throw new InvalidOperationException(
                "The bot queue storage needs UseSlidingInvisibilityTimeout = true, or a long run goes back to the queue and runs twice.");
        if (options.InvisibilityTimeout < settings.JobInvisibilityTimeout())
            throw new InvalidOperationException(
                $"The bot queue storage InvisibilityTimeout must be at least {settings.JobInvisibilityTimeout().TotalMinutes:0} min " +
                "(the user lock + margin), or the job of a crashed worker comes back while its user is still locked.");
        if (options.DistributedLockTimeout < settings.UserLockTimeout())
            throw new InvalidOperationException(
                $"The bot queue storage DistributedLockTimeout must be at least BotQueue:RunTimeoutMinutes + {BotQueueSettings.USER_LOCK_MARGIN_MINUTES} minutes " +
                $"({settings.UserLockTimeout().TotalMinutes:0} min), or the user lock expires while the run is still going.");
    }

    /// <summary>
    /// The local bot's LinkedIn services and AI analysis, unchanged, with the run's user settings: inside a cloud run
    /// scope, <c>IOptions&lt;JobSearchSettings&gt;</c> / <c>IOptions&lt;LinkedInSettings&gt;</c> / <c>IOptions&lt;ResumeSettings&gt;</c>
    /// come from the scoped <see cref="CloudRunContext"/> and <see cref="IChatGptService"/> reads the user's resume
    /// (<see cref="SaasChatGptAppService"/>) instead of resume.md. The services keep their lifetimes (Transient) and are
    /// resolved only in that scope.
    /// </summary>
    private static void AddCloudRunSettings(IServiceCollection services)
    {
        services.AddScoped<CloudRunContext>();
        services.AddTransient<IExternalApplyUrlAppService, ExternalApplyUrlAppService>();
        services.AddScoped<IOptions<JobSearchSettings>>(sp => Options.Create(sp.GetRequiredService<CloudRunContext>().JobSearch));
        services.AddScoped<IOptions<LinkedInSettings>>(sp => Options.Create(sp.GetRequiredService<CloudRunContext>().LinkedIn));
        services.AddScoped<IOptions<ResumeSettings>>(sp => Options.Create(sp.GetRequiredService<CloudRunContext>().Resume));
        services.RemoveAll<IChatGptService>();
        services.AddScoped<IChatGptService, SaasChatGptAppService>();
    }

    /// <summary>
    /// Fail fast on browser settings the cloud cannot run with: Browser:Headless must be true (no screen), Browser:
    /// SaveDiagnostics false (the files hold users' filled forms) and the watchdog longer than the run timeout.
    /// </summary>
    public static void ValidateCloudBrowserSettings(CloudBrowserSettings settings, BrowserSettings browser, BotQueueSettings queue)
    {
        if (!browser.Headless)
            throw new InvalidOperationException("Browser:Headless must be true in the CloudWorker (set Browser__Headless=true).");
        if (browser.SaveDiagnostics)
            throw new InvalidOperationException(
                "Browser:SaveDiagnostics must be false in the CloudWorker: the diagnostics hold users' personal data.");
        if (settings.MaxConcurrentContexts < 1)
            throw new InvalidOperationException("CloudBrowser:MaxConcurrentContexts must be at least 1.");
        if (settings.ActionTimeoutSeconds < 1)
            throw new InvalidOperationException("CloudBrowser:ActionTimeoutSeconds must be at least 1.");
        if (settings.MaxContextMinutes <= queue.RunTimeoutMinutes)
            throw new InvalidOperationException(
                "CloudBrowser:MaxContextMinutes must be greater than BotQueue:RunTimeoutMinutes (the watchdog is the fallback).");
        if (settings.MaxApplicationsPerRun < 1)
            throw new InvalidOperationException("CloudBrowser:MaxApplicationsPerRun must be at least 1.");
        if (settings.MaxFormSteps < 1)
            throw new InvalidOperationException("CloudBrowser:MaxFormSteps must be at least 1.");
        if (settings.MaxExternalJobsPerRun < 1)
            throw new InvalidOperationException("CloudBrowser:MaxExternalJobsPerRun must be at least 1.");
        if (settings.MaxExternalPages < 1)
            throw new InvalidOperationException("CloudBrowser:MaxExternalPages must be at least 1.");
    }

    /// <summary>Fail fast on a BotQueue section that would break the queue.</summary>
    public static void ValidateBotQueueSettings(BotQueueSettings settings)
    {
        if (settings.MaxAttempts < 1)
            throw new InvalidOperationException("BotQueue:MaxAttempts must be at least 1.");
        if (settings.WorkerCount < 1)
            throw new InvalidOperationException("BotQueue:WorkerCount must be at least 1.");
        if (settings.RetryDelaysSeconds.Any(d => d < 0))
            throw new InvalidOperationException("BotQueue:RetryDelaysSeconds cannot be negative.");
        if (settings.RunTimeoutMinutes < 1)
            throw new InvalidOperationException("BotQueue:RunTimeoutMinutes must be at least 1.");
        if (settings.MaxDispatchPerMinute < 1)
            throw new InvalidOperationException("BotQueue:MaxDispatchPerMinute must be at least 1.");
        if (string.IsNullOrWhiteSpace(settings.HangfireSchema) || settings.HangfireSchema == SaasDbContext.Schema)
            throw new InvalidOperationException($"BotQueue:HangfireSchema is required and cannot be \"{SaasDbContext.Schema}\".");
    }

    /// <summary>
    /// Registers (or updates) the recurring dispatcher, every minute. Idempotent: safe on every start of every
    /// CloudWorker instance.
    /// </summary>
    public static void ScheduleCloudBotDispatcher(this IServiceProvider services) =>
        services.GetRequiredService<IRecurringJobManager>().AddOrUpdate<DispatchDueSearchesJob>(
            DispatchDueSearchesJob.RECURRING_JOB_ID,
            job => job.RunAsync(CancellationToken.None),
            Cron.Minutely());

    /// <summary>
    /// Registers the account services of the API (skill dotnet-auth): <see cref="JwtSettings"/> (validated here, so
    /// the API does not start without a valid Jwt:Secret), password hashing, JWT signing, the user repository and
    /// <see cref="IAuthService"/>. Must run after <see cref="RegisterSaas"/>. The host only adds the JWT bearer
    /// pipeline (it reads the same <see cref="JwtSettings"/>).
    /// </summary>
    public static IServiceCollection RegisterSaasAuth(this IServiceCollection services, IConfiguration configuration)
    {
        var section = configuration.GetSection(JwtSettings.SectionName);
        ValidateJwtSettings(section.Get<JwtSettings>() ?? new JwtSettings());
        services.Configure<JwtSettings>(section);

        services.AddSingleton<IPasswordHashAppService, PasswordHashAppService>();
        services.AddSingleton<IJwtTokenAppService, JwtTokenAppService>();
        services.AddScoped<IUserRepository, SaasUserRepository>();
        services.AddScoped<IAuthService, AuthService>();

        return services;
    }

    /// <summary>
    /// Data Protection for the encryption at rest of users' data: application "LinkedinBot.Saas", key ring in the SaaS
    /// database (shared by every instance and restart). The key encryption is added by
    /// <see cref="RegisterSaasKeyEncryption"/>.
    /// </summary>
    private static void AddSaasDataProtection(this IServiceCollection services)
    {
        services.AddDataProtection().SetApplicationName(UserDataProtector.ROOT_PURPOSE);
        services.AddSingleton<IConfigureOptions<KeyManagementOptions>>(sp =>
            new ConfigureOptions<KeyManagementOptions>(options =>
                options.XmlRepository = new SaasDataProtectionKeyRepository(sp.GetRequiredService<IServiceScopeFactory>())));
        services.AddSingleton<IUserDataProtector, UserDataProtector>();
    }

    /// <summary>
    /// Encrypts the Data Protection keys with the certificate DataProtection:CertificatePath, since they live next to
    /// the ciphertext in the database. Required outside Development (fail fast); in Development without a certificate
    /// the keys stay unencrypted and this returns false, so the host can warn. Must run after <see cref="RegisterSaas"/>.
    /// </summary>
    public static bool RegisterSaasKeyEncryption(this IServiceCollection services, IConfiguration configuration, bool isDevelopment)
    {
        var section = configuration.GetSection(DataProtectionSettings.SectionName);
        services.Configure<DataProtectionSettings>(section);
        var settings = section.Get<DataProtectionSettings>() ?? new DataProtectionSettings();

        // Key rotation: a new key every KeyLifetimeDays; old keys keep decrypting (and the LinkedIn session is
        // encrypted again with the new key when read).
        if (settings.KeyLifetimeDays < DataProtectionSettings.MIN_KEY_LIFETIME_DAYS)
            throw new InvalidOperationException(
                $"DataProtection:KeyLifetimeDays must be at least {DataProtectionSettings.MIN_KEY_LIFETIME_DAYS}.");
        services.AddDataProtection().SetDefaultKeyLifetime(TimeSpan.FromDays(settings.KeyLifetimeDays));

        if (string.IsNullOrWhiteSpace(settings.CertificatePath))
        {
            if (isDevelopment)
                return false;
            throw new InvalidOperationException(
                "DataProtection:CertificatePath is required outside Development: it encrypts the keys that protect " +
                "the users' resumes and LinkedIn sessions. Set the DataProtection__CertificatePath variable.");
        }

        var certificate = LoadCertificate(settings);
        services.AddDataProtection().ProtectKeysWithCertificate(certificate);
        return true;
    }

    private static X509Certificate2 LoadCertificate(DataProtectionSettings settings)
    {
        if (!File.Exists(settings.CertificatePath))
            throw new InvalidOperationException($"DataProtection:CertificatePath not found: {settings.CertificatePath}");
        var certificate = new X509Certificate2(settings.CertificatePath,
            string.IsNullOrEmpty(settings.CertificatePassword) ? null : settings.CertificatePassword);
        if (!certificate.HasPrivateKey)
            throw new InvalidOperationException("The DataProtection certificate must include its private key (PFX).");
        return certificate;
    }

    /// <summary>Fail fast: Jwt:Secret with at least 32 bytes and a positive Jwt:ExpirationDays.</summary>
    public static void ValidateJwtSettings(JwtSettings settings)
    {
        if (Encoding.UTF8.GetByteCount(settings.Secret ?? string.Empty) < JwtSettings.MIN_SECRET_BYTES)
            throw new InvalidOperationException(
                $"Jwt:Secret must have at least {JwtSettings.MIN_SECRET_BYTES} bytes. Set the Jwt__Secret variable.");
        if (settings.ExpirationDays <= 0)
            throw new InvalidOperationException("Jwt:ExpirationDays must be greater than zero.");
    }

    /// <summary>
    /// Applies the SaaS EF migrations ("saas" schema only) when <c>SaasDatabase:ApplyMigrationsOnStartup</c> is
    /// true (default). With several API replicas, disable it and apply the migrations once before the rollout.
    /// </summary>
    public static async Task MigrateSaasDatabaseAsync(this IServiceProvider services, CancellationToken cancellationToken = default)
    {
        var settings = services.GetRequiredService<IOptions<SaasDatabaseSettings>>().Value;
        if (!settings.ApplyMigrationsOnStartup)
            return;

        using var scope = services.CreateScope();
        var context = scope.ServiceProvider.GetRequiredService<SaasDbContext>();
        await context.Database.MigrateAsync(cancellationToken);
    }
}
