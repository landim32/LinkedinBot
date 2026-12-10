using LinkedinBot.Api.Handlers;
using LinkedinBot.Api.Middleware;
using LinkedinBot.DTO.Models;
using Microsoft.AspNetCore.HttpOverrides;
using Microsoft.Extensions.Options;
using Microsoft.OpenApi.Models;

namespace LinkedinBot.Api.Extensions;

/// <summary>
/// Host-only wiring of the API (everything that needs ASP.NET Core). Business and infrastructure services are
/// registered by LinkedinBot.Application; this keeps Console/Worker free of ASP.NET Core.
/// </summary>
public static class ApiSetup
{
    public static IServiceCollection AddApiControllers(this IServiceCollection services, IConfiguration configuration)
    {
        services.Configure<SwaggerSettings>(configuration.GetSection(SwaggerSettings.SectionName));

        services
            .AddControllers(options =>
            {
                // Required fields are checked by the domain services (same messages for every client).
                options.SuppressImplicitRequiredAttributeForNonNullableReferenceTypes = true;
            });

        services.AddEndpointsApiExplorer();
        services.AddSwaggerGen(options =>
        {
            options.SwaggerDoc("v1", new OpenApiInfo { Title = "LinkedinBot API", Version = "v1" });
        });

        // Unexpected errors: logged and answered with a generic 500 (GlobalExceptionHandler).
        services.AddExceptionHandler<GlobalExceptionHandler>();
        services.AddProblemDetails();

        // The API runs behind a reverse proxy (Docker / ingress): trust X-Forwarded-For / X-Forwarded-Proto.
        services.Configure<ForwardedHeadersOptions>(options =>
        {
            options.ForwardedHeaders = ForwardedHeaders.XForwardedFor | ForwardedHeaders.XForwardedProto;
            options.KnownNetworks.Clear();
            options.KnownProxies.Clear();
        });

        services.AddHealthChecks();

        return services;
    }

    /// <summary>Swagger is always on in Development; elsewhere only with Swagger:Enabled=true.</summary>
    public static WebApplication UseApiSwagger(this WebApplication app)
    {
        var settings = app.Services.GetRequiredService<IOptions<SwaggerSettings>>().Value;
        if (app.Environment.IsDevelopment() || settings.Enabled)
        {
            app.UseSwagger();
            app.UseSwaggerUI();
        }

        return app;
    }

    /// <summary>
    /// Current SaaS user of the request, from the JWT "sub" claim. Must be placed after UseAuthentication().
    /// </summary>
    public static WebApplication UseApiCurrentUser(this WebApplication app)
    {
        app.UseMiddleware<CurrentUserMiddleware>();
        return app;
    }
}
