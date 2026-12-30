using LinkedinBot.Domain.Saas.Models;
using LinkedinBot.Infra.Saas.AppServices;
using LinkedinBot.Infra.Saas.Data;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;

namespace LinkedinBot.Tests.Infra;

/// <summary>
/// In-memory SQLite database with the SaasDbContext model (relational: FKs, unique indexes, query filters).
/// Each <see cref="CreateContext"/> call gets its own current user, like one DI scope per request/job.
/// </summary>
public sealed class SaasTestDatabase : IDisposable
{
    private readonly SqliteConnection _connection;
    private readonly DbContextOptions<SaasDbContext> _options;

    public SaasTestDatabase()
    {
        _connection = new SqliteConnection("DataSource=:memory:");
        _connection.Open();
        _options = new DbContextOptionsBuilder<SaasDbContext>().UseSqlite(_connection).Options;

        using var context = CreateContext(0);
        context.Database.EnsureCreated();
    }

    public SaasDbContext CreateContext(long currentUserId, params IInterceptor[] interceptors)
    {
        var currentUser = new CurrentUserContext();
        if (currentUserId > 0)
            currentUser.SetUser(currentUserId);
        var options = interceptors.Length == 0
            ? _options
            : new DbContextOptionsBuilder<SaasDbContext>(_options).AddInterceptors(interceptors).Options;
        return new SaasDbContext(options, currentUser);
    }

    public long AddUser(string email)
    {
        using var context = CreateContext(0);
        var user = new User { Name = "Test", Email = email, CreatedAt = DateTime.UtcNow };
        context.Users.Add(user);
        context.SaveChanges();
        return user.UserId;
    }

    public void Dispose() => _connection.Dispose();
}
