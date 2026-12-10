using System.Text;
using FluentValidation;
using LinkedinBot.Domain.Saas.Repositories.Interfaces;
using LinkedinBot.Domain.Saas.Services;
using LinkedinBot.Domain.Saas.Services.Interfaces;
using LinkedinBot.Domain.Saas.Validators;
using LinkedinBot.DTO.Models;
using LinkedinBot.DTO.SearchPreferences;
using LinkedinBot.Infra.Interfaces.AppServices;
using LinkedinBot.Infra.Saas.AppServices;
using LinkedinBot.Infra.Saas.Data;
using LinkedinBot.Infra.Saas.Repositories;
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
    /// per-user search preferences (repository, validator and service) and the database health check. Must run after <see cref="Initializer.RegisterServices"/>: it replaces the local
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

        services.AddHealthChecks().AddDbContextCheck<SaasDbContext>("database");

        return services;
    }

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
