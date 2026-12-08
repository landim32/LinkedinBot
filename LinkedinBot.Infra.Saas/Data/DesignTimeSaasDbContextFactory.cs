using LinkedinBot.Infra.Interfaces.AppServices;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Design;

namespace LinkedinBot.Infra.Saas.Data;

public class DesignTimeSaasDbContextFactory : IDesignTimeDbContextFactory<SaasDbContext>
{
    public SaasDbContext CreateDbContext(string[] args)
    {
        var optionsBuilder = new DbContextOptionsBuilder<SaasDbContext>();
        optionsBuilder.UseNpgsql(
            "Host=localhost;Database=linkedinbot;Username=linkedinbot;Password=linkedinbot",
            npgsql => npgsql.MigrationsHistoryTable("__EFMigrationsHistory", SaasDbContext.Schema));
        return new SaasDbContext(optionsBuilder.Options, new NoUser());
    }

    private sealed class NoUser : ICurrentUserAccessor
    {
        public Guid UserId => Guid.Empty;
    }
}
