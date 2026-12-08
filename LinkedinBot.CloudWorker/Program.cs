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

    // Shared bot services, the SaaS layer and the cloud bot queue (scheduling store, dispatcher, run executor).
    builder.Services.RegisterServices(builder.Configuration);
    builder.Services.RegisterSaas(builder.Configuration);
    builder.Services.RegisterCloudBot(builder.Configuration);

    // Same Data Protection keys + certificate as the Api: needed to read the users' LinkedIn sessions.
    if (!builder.Services.AddSaasKeyEncryption(builder.Configuration, builder.Environment.IsDevelopment()))
        Log.Warning("DataProtection:CertificatePath not set: Data Protection keys are stored unencrypted (Development only).");

    // Hangfire (Postgres storage, retries, dead-letter, server): Extensions/CloudWorkerSetup.cs
    builder.Services.AddCloudBotQueue(builder.Configuration, CloudWorkerSetup.UsePostgres(builder.Configuration));

    var host = builder.Build();
    host.Services.ScheduleDispatcher();

    await host.RunAsync();
}
catch (Exception ex) when (ex is not HostAbortedException)
{
    Log.Fatal(ex, "CloudWorker terminated unexpectedly");
}
finally
{
    await Log.CloseAndFlushAsync();
}
