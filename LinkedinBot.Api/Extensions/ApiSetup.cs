using Microsoft.OpenApi.Models;

namespace LinkedinBot.Api.Extensions;

/// <summary>
/// Host-only wiring of the API (everything that needs ASP.NET Core). Business and infrastructure services are
/// registered by LinkedinBot.Application; this keeps Console/Worker free of ASP.NET Core.
/// </summary>
public static class ApiSetup
{
    public static IServiceCollection AddApiControllers(this IServiceCollection services)
    {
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

        return services;
    }
}
