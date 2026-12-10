using System.Text;
using System.Threading.RateLimiting;
using LinkedinBot.Api.Auth;
using LinkedinBot.Api.Handlers;
using LinkedinBot.Api.Middleware;
using LinkedinBot.DTO.Models;
using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.AspNetCore.HttpOverrides;
using Microsoft.Extensions.Options;
using Microsoft.IdentityModel.Tokens;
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

            options.AddSecurityDefinition("Bearer", new OpenApiSecurityScheme
            {
                Type = SecuritySchemeType.Http,
                Scheme = "bearer",
                BearerFormat = "JWT",
                In = ParameterLocation.Header,
                Description = "Only the JWT returned by api/auth/login or api/auth/register."
            });
            options.AddSecurityRequirement(new OpenApiSecurityRequirement
            {
                {
                    new OpenApiSecurityScheme { Reference = new OpenApiReference { Type = ReferenceType.SecurityScheme, Id = "Bearer" } },
                    Array.Empty<string>()
                }
            });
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

    /// <summary>
    /// JWT bearer authentication (skill dotnet-auth). The settings are the <see cref="JwtSettings"/> registered and
    /// validated by RegisterSaasAuth (LinkedinBot.Application); the host only configures the pipeline.
    /// </summary>
    public static IServiceCollection AddApiAuthentication(this IServiceCollection services)
    {
        services.AddAuthentication(JwtBearerDefaults.AuthenticationScheme).AddJwtBearer();
        services.AddOptions<JwtBearerOptions>(JwtBearerDefaults.AuthenticationScheme)
            .Configure<IOptions<JwtSettings>>((options, jwtOptions) =>
            {
                var jwt = jwtOptions.Value;
                options.MapInboundClaims = false; // claims keep their short names: sub, email, name, role
                options.TokenValidationParameters = new TokenValidationParameters
                {
                    ValidateIssuer = true,
                    ValidIssuer = jwt.Issuer,
                    ValidateAudience = true,
                    ValidAudience = jwt.Audience,
                    ValidateLifetime = true,
                    ValidateIssuerSigningKey = true,
                    IssuerSigningKey = new SymmetricSecurityKey(Encoding.UTF8.GetBytes(jwt.Secret)),
                    ValidAlgorithms = [SecurityAlgorithms.HmacSha256],
                    ClockSkew = TimeSpan.FromMinutes(1),
                    NameClaimType = "name",
                    RoleClaimType = "role"
                };
            });
        services.AddAuthorization();

        return services;
    }

    /// <summary>
    /// Rate limits (<see cref="RateLimitSettings"/>): brute-force protection of register/login per client IP (from
    /// X-Forwarded-For: UseForwardedHeaders runs first), and resume upload/regeneration (AI cost) per user.
    /// </summary>
    public static IServiceCollection AddApiRateLimiting(this IServiceCollection services, IConfiguration configuration)
    {
        services.Configure<RateLimitSettings>(configuration.GetSection(RateLimitSettings.SectionName));

        services.AddRateLimiter(options =>
        {
            options.RejectionStatusCode = StatusCodes.Status429TooManyRequests;
            options.AddPolicy(RateLimitPolicies.AUTH, context =>
            {
                var permitLimit = context.RequestServices.GetRequiredService<IOptions<RateLimitSettings>>().Value.AuthPerMinute;
                return RateLimitPartition.GetFixedWindowLimiter(
                    context.Connection.RemoteIpAddress?.ToString() ?? "unknown",
                    _ => new FixedWindowRateLimiterOptions { PermitLimit = permitLimit, Window = TimeSpan.FromMinutes(1) });
            });
            options.AddPolicy(RateLimitPolicies.RESUME, context =>
            {
                var permitLimit = context.RequestServices.GetRequiredService<IOptions<RateLimitSettings>>().Value.ResumePer10Minutes;
                // Authenticated endpoints: the user from the token (UseAuthentication runs first).
                var partition = context.User.FindFirst("sub")?.Value is { } sub
                    ? $"user:{sub}"
                    : $"ip:{context.Connection.RemoteIpAddress}";
                return RateLimitPartition.GetFixedWindowLimiter(
                    partition,
                    _ => new FixedWindowRateLimiterOptions { PermitLimit = permitLimit, Window = TimeSpan.FromMinutes(10) });
            });
        });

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
