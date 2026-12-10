using LinkedinBot.Api.Extensions;
using LinkedinBot.Application;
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

    // Shared bot services (same wiring as Console/Worker), then the SaaS layer on top: separate database
    // ("saas" schema), current user, per-user job history, accounts (JWT) and database health check.
    builder.Services.RegisterServices(builder.Configuration);
    builder.Services.RegisterSaas(builder.Configuration);
    builder.Services.RegisterSaasAuth(builder.Configuration);
    if (!builder.Services.RegisterSaasKeyEncryption(builder.Configuration, builder.Environment.IsDevelopment()))
        Log.Warning("DataProtection:CertificatePath not set: Data Protection keys are stored unencrypted (Development only).");

    // Host-only (ASP.NET Core) wiring: Extensions/ApiSetup.cs
    builder.Services.AddApiControllers(builder.Configuration);
    builder.Services.AddApiAuthentication();
    builder.Services.AddApiRateLimiting(builder.Configuration);

    var app = builder.Build();

    // SaaS migrations ("saas" schema only); see SaasDatabase:ApplyMigrationsOnStartup.
    await app.Services.MigrateSaasDatabaseAsync();

    app.UseForwardedHeaders();
    app.UseExceptionHandler();
    app.UseSerilogRequestLogging();
    app.UseApiSwagger();
    app.UseAuthentication();
    app.UseApiCurrentUser(); // needs the authenticated principal
    app.UseAuthorization();
    app.UseRateLimiter();

    app.MapHealthChecks("/health");
    app.MapControllers();

    await app.RunAsync();
}
catch (Exception ex) when (ex is not HostAbortedException)
{
    Log.Fatal(ex, "API terminated unexpectedly");
    Environment.ExitCode = 1;
}
finally
{
    await Log.CloseAndFlushAsync();
}

// Exposed for integration tests (WebApplicationFactory<Program>).
public partial class Program;
