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
    builder.Services.AddApiControllers();
    builder.Services.AddHealthChecks();

    var app = builder.Build();

    app.UseSerilogRequestLogging();

    // Swagger is always on in Development; elsewhere enable it with Swagger:Enabled=true.
    if (app.Environment.IsDevelopment() || app.Configuration.GetValue<bool>("Swagger:Enabled"))
    {
        app.UseSwagger();
        app.UseSwaggerUI();
    }

    app.MapHealthChecks("/health");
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
