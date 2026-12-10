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

/// <summary>Resume PDF upload limits. Section "ResumeUpload".</summary>
public class ResumeUploadSettings
{
    public const string SectionName = "ResumeUpload";

    /// <summary>Max size of the PDF (default 5 MB). Larger uploads get 413.</summary>
    public long MaxSizeBytes { get; set; } = 5 * 1024 * 1024;

    /// <summary>PDFs with more pages are rejected before any page is read (limits CPU/memory per upload).</summary>
    public int MaxPages { get; set; } = 20;

    /// <summary>Text extraction is cancelled after this time (checked between pages).</summary>
    public int ExtractionTimeoutSeconds { get; set; } = 20;

    /// <summary>Max characters of extracted text sent to the AI for the Markdown conversion (the rest is cut).</summary>
    public int MaxTextCharacters { get; set; } = 30_000;
}

/// <summary>Local file storage of the SaaS (users' resume PDFs). Section "FileStorage".</summary>
public class FileStorageSettings
{
    public const string SectionName = "FileStorage";

    /// <summary>Root folder; files go under users/{userId}/... (the api-data volume in docker-compose).</summary>
    public string LocalPath { get; set; } = "./data/files";
}

/// <summary>
/// Encryption at rest of users' data (ASP.NET Core Data Protection). Section "DataProtection". The keys live in the
/// SaaS database, so outside Development they are themselves encrypted with this certificate: otherwise a database
/// dump would hold both the keys and the ciphertext.
/// </summary>
public class DataProtectionSettings
{
    public const string SectionName = "DataProtection";

    /// <summary>PFX that encrypts the Data Protection keys. Required outside Development; never in Git.</summary>
    public string CertificatePath { get; set; } = string.Empty;

    public string CertificatePassword { get; set; } = string.Empty;

    /// <summary>Data Protection requires keys to live at least a week.</summary>
    public const int MIN_KEY_LIFETIME_DAYS = 7;

    /// <summary>Key rotation: a new key is created every this many days (old keys keep decrypting).</summary>
    public int KeyLifetimeDays { get; set; } = 90;
}
