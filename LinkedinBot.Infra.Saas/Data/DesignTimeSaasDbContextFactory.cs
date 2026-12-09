using LinkedinBot.Infra.Saas.AppServices;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Design;

namespace LinkedinBot.Infra.Saas.Data;

/// <summary>Used only by "dotnet ef" (migrations); never at runtime.</summary>
public class DesignTimeSaasDbContextFactory : IDesignTimeDbContextFactory<SaasDbContext>
{
    public SaasDbContext CreateDbContext(string[] args)
    {
        var optionsBuilder = new DbContextOptionsBuilder<SaasDbContext>();
        optionsBuilder.UseNpgsql(
            "Host=localhost;Database=linkedinbot;Username=linkedinbot;Password=linkedinbot",
            npgsql => npgsql.MigrationsHistoryTable("__EFMigrationsHistory", SaasDbContext.Schema));
        return new SaasDbContext(optionsBuilder.Options, new CurrentUserContext());
    }
}
