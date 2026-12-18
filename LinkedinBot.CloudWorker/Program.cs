using LinkedinBot.Application;
using LinkedinBot.CloudWorker.Extensions;
using Serilog;

Log.Logger = new LoggerConfiguration()
    .WriteTo.Console()
    .CreateBootstrapLogger();

try
{
    var builder = Host.CreateApplicationBuilder(args);
    builder.Services.AddSerilog((services, loggerConfig) => loggerConfig.ReadFrom.Configuration(builder.Configuration));

    // Shared bot services, the SaaS layer and the cloud bot queue (dispatcher, runs, Hangfire client and storage).
    builder.Services.RegisterServices(builder.Configuration);
    builder.Services.RegisterSaas(builder.Configuration);
    builder.Services.RegisterCloudBot(builder.Configuration);

    // Same Data Protection keys + certificate as the Api: needed to read the users' LinkedIn sessions.
    if (!builder.Services.RegisterSaasKeyEncryption(builder.Configuration, builder.Environment.IsDevelopment()))
        Log.Warning("DataProtection:CertificatePath not set: Data Protection keys are stored unencrypted (Development only).");

    // Host-only wiring (Hangfire server): Extensions/CloudWorkerSetup.cs
    builder.Services.AddCloudWorkerServer();

    var host = builder.Build();

    // The SaaS migrations are applied by the Api; the recurring dispatcher is registered by every instance (idempotent).
    host.Services.ScheduleCloudBotDispatcher();

    await host.RunAsync();
}
catch (Exception ex) when (ex is not HostAbortedException)
{
    Log.Fatal(ex, "CloudWorker terminated unexpectedly");
    Environment.ExitCode = 1;
}
finally
{
    await Log.CloseAndFlushAsync();
}
