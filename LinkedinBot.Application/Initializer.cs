using LinkedinBot.Domain.Services;
using LinkedinBot.Domain.Services.Interfaces;
using LinkedinBot.DTO.Models;
using LinkedinBot.Infra.Interfaces.AppServices;
using LinkedinBot.Infra.Json.Repositories;
using LinkedinBot.Infra.Postgres.Data;
using LinkedinBot.Infra.Postgres.Repositories;
using LinkedinBot.Infra.AppServices;
using LinkedinBot.Infra.Sqlite.Data;
using LinkedinBot.Infra.Sqlite.Repositories;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;

namespace LinkedinBot.Application;

public static class Initializer
{
    public static IServiceCollection RegisterServices(
        this IServiceCollection services, IConfiguration configuration)
    {
        // Settings
        services.Configure<LinkedInSettings>(configuration.GetSection(LinkedInSettings.SectionName));
        services.Configure<OpenAISettings>(configuration.GetSection(OpenAISettings.SectionName));
        services.Configure<JobSearchSettings>(configuration.GetSection(JobSearchSettings.SectionName));
        services.Configure<BrowserSettings>(configuration.GetSection(BrowserSettings.SectionName));
        services.Configure<ResumeSettings>(configuration.GetSection(ResumeSettings.SectionName));
        services.Configure<DataConnectionSettings>(configuration.GetSection(DataConnectionSettings.SectionName));

        // Validate mode/browser configuration before anything launches a browser.
        ValidateApplicationMode(configuration);

        // Job history repository (config-based selection)
        var jobHistorySection = configuration.GetSection(DataConnectionSettings.SectionName);
        var provider = jobHistorySection.GetValue<string>(nameof(DataConnectionSettings.Provider)) ?? "json";
        var connectionString = jobHistorySection.GetValue<string>(nameof(DataConnectionSettings.ConnectionString)) ?? string.Empty;

        switch (provider.ToLowerInvariant())
        {
            case "postgres":
                if (string.IsNullOrEmpty(connectionString))
                    throw new InvalidOperationException("DataConnection:ConnectionString is required when using Postgres provider.");
                services.AddDbContext<JobHistoryDbContext>(options => options.UseNpgsql(connectionString));
                services.AddScoped<IJobHistoryAppService, PostgresJobHistoryRepository>();
                break;

            case "sqlite":
                if (string.IsNullOrEmpty(connectionString))
                    connectionString = "Data Source=job-history.db";
                services.AddDbContext<SqliteJobHistoryDbContext>(options => options.UseSqlite(connectionString));
                services.AddScoped<IJobHistoryAppService, SqliteJobHistoryRepository>();
                break;

            default: // json
                services.AddSingleton<IJobHistoryAppService, JsonJobHistoryRepository>();
                break;
        }

        // Infrastructure services
        services.AddSingleton<IChatGptService, ChatGptAppService>();
        services.AddSingleton<IBrowserAppService, BrowserAppService>();
        services.AddTransient<ILinkedInAuthAppService, LinkedInAuthAppService>();
        services.AddTransient<ILinkedInSearchAppService, LinkedInSearchAppService>();
        services.AddTransient<ILinkedInApplyAppService, LinkedInApplyAppService>();

        services.AddTransient<IExternalApplyAppService, ExternalApplyAppService>();

        // Domain services
        services.AddTransient<IJobAnalyzerService, JobAnalyzerService>();
        services.AddTransient<IJobRoutingService, JobRoutingService>();

        return services;
    }

    /// <summary>
    /// Fails fast on an unusable mode/browser combination. This runs during host construction —
    /// before Playwright starts — so an invalid configuration never opens a browser.
    /// </summary>
    private static void ValidateApplicationMode(IConfiguration configuration)
    {
        var jobSearchSection = configuration.GetSection(JobSearchSettings.SectionName);
        var rawMode = jobSearchSection.GetValue<string>(nameof(JobSearchSettings.ApplicationMode))
                      ?? nameof(ApplicationMode.EasyApplyOnly);

        if (!Enum.TryParse<ApplicationMode>(rawMode, ignoreCase: true, out var mode))
        {
            throw new InvalidOperationException(
                $"JobSearch:ApplicationMode has an unrecognized value '{rawMode}'. " +
                $"Valid values: {nameof(ApplicationMode.EasyApplyOnly)}, " +
                $"{nameof(ApplicationMode.ExternalOnly)}, {nameof(ApplicationMode.Both)}.");
        }

        var browserSection = configuration.GetSection(BrowserSettings.SectionName);
        var headless = browserSection.GetValue<bool>(nameof(BrowserSettings.Headless));

        var needsVisibleBrowser = mode is ApplicationMode.ExternalOnly or ApplicationMode.Both;
        if (needsVisibleBrowser && headless)
        {
            throw new InvalidOperationException(
                $"JobSearch:ApplicationMode '{mode}' requires a visible browser, but Browser:Headless " +
                $"is true. Set Browser:Headless to false, or use ApplicationMode " +
                $"'{nameof(ApplicationMode.EasyApplyOnly)}'.");
        }

        var maxOpenTabs = browserSection.GetValue<int?>(nameof(BrowserSettings.MaxOpenTabs)) ?? 5;
        if (maxOpenTabs < 0)
        {
            throw new InvalidOperationException(
                $"Browser:MaxOpenTabs must be zero or greater (found {maxOpenTabs}). " +
                "A negative value is not a synonym for unlimited.");
        }
    }
}
