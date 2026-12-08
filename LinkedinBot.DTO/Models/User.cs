using Microsoft.AspNetCore.Identity;

namespace LinkedinBot.DTO.Models;

/// <summary>
/// SaaS account (ASP.NET Identity, UserName = Email) and owner (tenant) of all SaaS data.
/// Not used by the local bot (Console/Worker).
/// </summary>
public class User : IdentityUser<Guid>
{
    public string Name { get; set; } = string.Empty;
    public DateTime CreatedAt { get; set; }
}
