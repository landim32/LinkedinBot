namespace LinkedinBot.DTO.Models;

// Settings used only by the SaaS (LinkedinBot.Api). The local bot (Console/Worker) does not read them.

public class SaasDatabaseSettings
{
    public const string SectionName = "SaasDatabase";

    /// <summary>Postgres connection string of the SaaS database (tables live in the "saas" schema).</summary>
    public string ConnectionString { get; set; } = string.Empty;
}

public class JwtSettings
{
    public const string SectionName = "Jwt";

    public string Issuer { get; set; } = "LinkedinBot";
    public string Audience { get; set; } = "LinkedinBot";

    /// <summary>HMAC-SHA256 key, at least 32 bytes. Keep it secret (appsettings.json / env var only).</summary>
    public string SigningKey { get; set; } = string.Empty;

    public int AccessTokenMinutes { get; set; } = 15;
    public int RefreshTokenDays { get; set; } = 14;
    public int ExtensionRefreshTokenDays { get; set; } = 30;
}

public class EmailSettings
{
    public const string SectionName = "Email";

    /// <summary>When empty, e-mails are not sent: only logged (body at Debug level).</summary>
    public string SmtpHost { get; set; } = string.Empty;
    public int SmtpPort { get; set; } = 587;
    public bool EnableSsl { get; set; } = true;
    public string Username { get; set; } = string.Empty;
    public string Password { get; set; } = string.Empty;
    public string FromAddress { get; set; } = "no-reply@linkedinbot.local";
    public string FromName { get; set; } = "LinkedinBot";
}

public class WebAppSettings
{
    public const string SectionName = "WebApp";

    /// <summary>Base URL of the web panel, used to build e-mail confirmation and password reset links.</summary>
    public string BaseUrl { get; set; } = "http://localhost:3000";
}

public class ResumeUploadSettings
{
    public const string SectionName = "ResumeUpload";

    public long MaxSizeBytes { get; set; } = 5 * 1024 * 1024;

    /// <summary>Max characters of extracted text sent to the AI for markdown conversion.</summary>
    public int MaxTextCharacters { get; set; } = 30_000;
}

public class FileStorageSettings
{
    public const string SectionName = "FileStorage";

    /// <summary>Root folder of the local file storage (one sub-folder per user).</summary>
    public string LocalPath { get; set; } = "./data/files";
}
