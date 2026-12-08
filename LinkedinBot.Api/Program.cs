using LinkedinBot.Api.Extensions;
using LinkedinBot.Application;
using LinkedinBot.Infra.Interfaces.AppServices;
using Microsoft.AspNetCore.Identity;
using Serilog;

Log.Logger = new LoggerConfiguration()
    .WriteTo.Console()
    .CreateBootstrapLogger();

try
{
    var builder = WebApplication.CreateBuilder(args);

    builder.Host.UseSerilog((context, services, loggerConfig) =>
    {
        loggerConfig.ReadFrom.Configuration(context.Configuration);
    });

    // Shared bot services (same wiring as Console/Worker), then the SaaS layer on top: separate
    // multi-tenant database ("saas" schema), Identity, domain services, e-mail, health check.
    builder.Services.RegisterServices(builder.Configuration);
    builder.Services.RegisterSaas(builder.Configuration).AddDefaultTokenProviders();

    // Host-only (ASP.NET Core) wiring: Extensions/ApiSetup.cs
    builder.Services.AddApiDataProtection(builder.Configuration, builder.Environment);
    builder.Services.AddApiAuthentication(builder.Configuration);
    builder.Services.AddApiRateLimiting(builder.Configuration);
    builder.Services.AddApiControllers();

    var app = builder.Build();

    // Ensure the SaaS database is ready (applies its EF migrations, "saas" schema only),
    // so the database health check reflects a usable database.
    using (var scope = app.Services.CreateScope())
    {
        await scope.ServiceProvider.GetRequiredService<IJobHistoryAppService>().LoadAsync();
    }

    app.UseSerilogRequestLogging();

    // Swagger is always on in Development; elsewhere enable it with Swagger:Enabled=true.
    if (app.Environment.IsDevelopment() || app.Configuration.GetValue<bool>("Swagger:Enabled"))
    {
        app.UseSwagger();
        app.UseSwaggerUI();
    }

    app.UseAuthentication();
    app.UseAuthorization();
    app.UseRateLimiter(); // after authentication, so limits can be per user

    app.MapHealthChecks("/health").AllowAnonymous();
    app.MapControllers();

    await app.RunAsync();
}
catch (Exception ex) when (ex is not HostAbortedException)
{
    Log.Fatal(ex, "API terminated unexpectedly");
}
finally
{
    await Log.CloseAndFlushAsync();
}

// Exposed for integration tests (WebApplicationFactory<Program>).
public partial class Program;
