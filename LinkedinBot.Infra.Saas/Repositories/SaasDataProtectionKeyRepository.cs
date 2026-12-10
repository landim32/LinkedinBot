using System.Xml.Linq;
using LinkedinBot.Infra.Saas.Data;
using Microsoft.AspNetCore.DataProtection.Repositories;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace LinkedinBot.Infra.Saas.Repositories;

/// <summary>
/// Data Protection key ring in the SaaS database, so every API instance and restart share the same keys (losing them
/// would make every encrypted resume unreadable). Data Protection uses it as a singleton: one scope per call.
/// </summary>
public class SaasDataProtectionKeyRepository : IXmlRepository
{
    private readonly IServiceScopeFactory _scopeFactory;

    public SaasDataProtectionKeyRepository(IServiceScopeFactory scopeFactory)
    {
        _scopeFactory = scopeFactory;
    }

    public IReadOnlyCollection<XElement> GetAllElements()
    {
        using var scope = _scopeFactory.CreateScope();
        var context = scope.ServiceProvider.GetRequiredService<SaasDbContext>();
        return context.DataProtectionKeys.AsNoTracking()
            .OrderBy(k => k.DataProtectionKeyId)
            .Select(k => k.Xml)
            .AsEnumerable()
            .Select(XElement.Parse)
            .ToList();
    }

    public void StoreElement(XElement element, string friendlyName)
    {
        using var scope = _scopeFactory.CreateScope();
        var context = scope.ServiceProvider.GetRequiredService<SaasDbContext>();
        context.DataProtectionKeys.Add(new DataProtectionKey
        {
            FriendlyName = friendlyName.Length > DataProtectionKey.FRIENDLY_NAME_MAX_LENGTH
                ? friendlyName[..DataProtectionKey.FRIENDLY_NAME_MAX_LENGTH]
                : friendlyName,
            Xml = element.ToString(SaveOptions.DisableFormatting)
        });
        context.SaveChanges();
    }
}
