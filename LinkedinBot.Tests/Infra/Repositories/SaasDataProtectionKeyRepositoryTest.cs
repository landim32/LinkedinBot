using System.Xml.Linq;
using LinkedinBot.Infra.Interfaces.AppServices;
using LinkedinBot.Infra.Saas.AppServices;
using LinkedinBot.Infra.Saas.Data;
using LinkedinBot.Infra.Saas.Repositories;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace LinkedinBot.Tests.Infra.Repositories;

public class SaasDataProtectionKeyRepositoryTest : IDisposable
{
    private readonly SqliteConnection _connection = new("DataSource=:memory:");
    private readonly ServiceProvider _provider;

    public SaasDataProtectionKeyRepositoryTest()
    {
        _connection.Open();
        var services = new ServiceCollection();
        services.AddDbContext<SaasDbContext>(o => o.UseSqlite(_connection));
        services.AddScoped<ICurrentUserAccessor, CurrentUserContext>();
        _provider = services.BuildServiceProvider();
        using var scope = _provider.CreateScope();
        scope.ServiceProvider.GetRequiredService<SaasDbContext>().Database.EnsureCreated();
    }

    public void Dispose()
    {
        _provider.Dispose();
        _connection.Dispose();
    }

    [Fact]
    public void StoreElement_ShouldBeReadBack_ByAnotherInstance()
    {
        // Arrange
        var factory = _provider.GetRequiredService<IServiceScopeFactory>();
        new SaasDataProtectionKeyRepository(factory).StoreElement(new XElement("key", new XAttribute("id", "1")), "key-1");
        new SaasDataProtectionKeyRepository(factory).StoreElement(new XElement("key", new XAttribute("id", "2")), new string('n', 300));

        // Act
        var elements = new SaasDataProtectionKeyRepository(factory).GetAllElements();

        // Assert
        Assert.Equal(["1", "2"], elements.Select(e => e.Attribute("id")!.Value));
    }
}
