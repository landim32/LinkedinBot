namespace LinkedinBot.DTO.Models;

/// <summary>Swagger UI / OpenAPI document of LinkedinBot.Api. Always on in Development.</summary>
public class SwaggerSettings
{
    public const string SectionName = "Swagger";

    /// <summary>Exposes Swagger outside Development. Default: false.</summary>
    public bool Enabled { get; set; }
}
