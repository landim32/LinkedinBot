using System.Threading.RateLimiting;
using LinkedinBot.Api.Auth;
using LinkedinBot.Application;
using LinkedinBot.DTO.Models;
using LinkedinBot.Infra.Interfaces.AppServices;
using LinkedinBot.Infra.Saas.AppServices;
using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using Microsoft.IdentityModel.Tokens;
using Microsoft.OpenApi.Models;
using Serilog;

namespace LinkedinBot.Api.Extensions;

/// <summary>
/// Host-only wiring of the API (everything that needs ASP.NET Core). Business and infrastructure services are
/// registered by LinkedinBot.Application (<c>RegisterServices</c> + <c>RegisterSaas</c>); this keeps Console/Worker
/// free of ASP.NET Core.
/// </summary>
public static class ApiSetup
{
    /// <summary>
    /// Data Protection keys (stored in the SaaS database) encrypt the users' LinkedIn sessions, so the keys
    /// themselves are encrypted with a certificate: otherwise a database dump would hold both keys and ciphertext.
    /// </summary>
    public static IServiceCollection AddApiDataProtection(
        this IServiceCollection services, IConfiguration configuration, IHostEnvironment environment)
    {
        if (!services.AddSaasKeyEncryption(configuration, environment.IsDevelopment()))
            Log.Warning("DataProtection:CertificatePath not set: Data Protection keys are stored unencrypted (Development only).");

        // E-mail confirmation and password reset links expire after this.
        services.Configure<DataProtectionTokenProviderOptions>(o => o.TokenLifespan = TimeSpan.FromHours(3));
        return services;
    }

    /// <summary>JWT bearer authentication and the scope-based authorization policies.</summary>
    public static IServiceCollection AddApiAuthentication(this IServiceCollection services, IConfiguration configuration)
    {
        // Current SaaS user comes from the JWT "sub" claim.
        services.AddHttpContextAccessor();
        services.AddScoped<ICurrentUserAccessor, HttpContextUserAccessor>();

        var jwtSettings = configuration.GetSection(JwtSettings.SectionName).Get<JwtSettings>() ?? new JwtSettings();
        var signingKey = JwtTokenAppService.CreateSigningKey(jwtSettings); // fails fast if the key is missing/short

        services
            .AddAuthentication(JwtBearerDefaults.AuthenticationScheme)
            .AddJwtBearer(options =>
            {
                options.MapInboundClaims = false; // keep "sub", "scope", ... as issued
                options.TokenValidationParameters = new TokenValidationParameters
                {
                    ValidateIssuer = true,
                    ValidIssuer = jwtSettings.Issuer,
                    ValidateAudience = true,
                    ValidAudience = jwtSettings.Audience,
                    ValidateIssuerSigningKey = true,
                    IssuerSigningKey = signingKey,
                    ValidateLifetime = true,
                    ClockSkew = TimeSpan.FromSeconds(30),
                    NameClaimType = "sub"
                };
            });

        services.AddAuthorization(options =>
        {
            // Secure by default: every endpoint needs a web panel token unless it opts out
            // ([AllowAnonymous]) or opts into the extension policy.
            var webOnly = new AuthorizationPolicyBuilder(JwtBearerDefaults.AuthenticationScheme)
                .RequireAuthenticatedUser()
                .RequireClaim(AuthPolicies.ScopeClaim, AuthScopes.Web)
                .Build();
            options.DefaultPolicy = webOnly;
            options.FallbackPolicy = webOnly;

            options.AddPolicy(AuthPolicies.Extension, policy => policy
                .AddAuthenticationSchemes(JwtBearerDefaults.AuthenticationScheme)
                .RequireAuthenticatedUser()
                .RequireClaim(AuthPolicies.ScopeClaim, AuthScopes.Web, AuthScopes.Extension));
        });

        return services;
    }

    public static IServiceCollection AddApiRateLimiting(this IServiceCollection services, IConfiguration configuration)
    {
        var authPermitLimit = configuration.GetValue("Auth:RateLimitPerMinute", 10);
        var resumePermitLimit = configuration.GetValue("ResumeUpload:RateLimitPer10Minutes", 5);

        services.AddRateLimiter(options =>
        {
            options.RejectionStatusCode = StatusCodes.Status429TooManyRequests;

            options.AddPolicy(RateLimitPolicies.Auth, context =>
                RateLimitPartition.GetFixedWindowLimiter(
                    context.Connection.RemoteIpAddress?.ToString() ?? "unknown",
                    _ => new FixedWindowRateLimiterOptions { PermitLimit = authPermitLimit, Window = TimeSpan.FromMinutes(1) }));

            options.AddPolicy(RateLimitPolicies.ResumeUpload, context =>
                RateLimitPartition.GetFixedWindowLimiter(
                    context.User.FindFirst("sub")?.Value ?? context.Connection.RemoteIpAddress?.ToString() ?? "unknown",
                    _ => new FixedWindowRateLimiterOptions { PermitLimit = resumePermitLimit, Window = TimeSpan.FromMinutes(10) }));
        });

        return services;
    }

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
            options.SwaggerDoc("v1", new() { Title = "LinkedinBot API", Version = "v1" });

            var bearer = new OpenApiSecurityScheme
            {
                Name = "Authorization",
                Type = SecuritySchemeType.Http,
                Scheme = "bearer",
                BearerFormat = "JWT",
                In = ParameterLocation.Header,
                Description = "Access token from /api/auth/login",
                Reference = new OpenApiReference { Type = ReferenceType.SecurityScheme, Id = "Bearer" }
            };
            options.AddSecurityDefinition("Bearer", bearer);
            options.AddSecurityRequirement(new OpenApiSecurityRequirement { [bearer] = Array.Empty<string>() });
        });

        return services;
    }
}
