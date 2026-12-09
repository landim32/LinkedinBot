namespace LinkedinBot.DTO.Models;

// Settings used only by the SaaS (LinkedinBot.Api). The local bot (Console/Worker) does not read them.

public class SaasDatabaseSettings
{
    public const string SectionName = "SaasDatabase";

    /// <summary>Postgres connection string of the SaaS database (tables live in the "saas" schema).</summary>
    public string ConnectionString { get; set; } = string.Empty;

    /// <summary>
    /// Applies the SaaS EF migrations when the API starts. Keep <c>true</c> for a single instance; with several
    /// replicas set it to <c>false</c> and apply the migrations once, before the rollout.
    /// </summary>
    public bool ApplyMigrationsOnStartup { get; set; } = true;
}
