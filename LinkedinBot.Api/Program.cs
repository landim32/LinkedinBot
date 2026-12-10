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

    // Shared bot services (same wiring as Console/Worker). The SaaS layer is added by the next issues.
    builder.Services.RegisterServices(builder.Configuration);

    // Host-only (ASP.NET Core) wiring: Extensions/ApiSetup.cs
    builder.Services.AddApiControllers(builder.Configuration);

    var app = builder.Build();

    app.UseForwardedHeaders();
    app.UseExceptionHandler();
    app.UseSerilogRequestLogging();
    app.UseApiSwagger();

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
