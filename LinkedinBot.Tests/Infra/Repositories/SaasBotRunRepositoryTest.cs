using LinkedinBot.Domain.Saas.Models;
using LinkedinBot.Infra.Saas.Repositories;
using Microsoft.EntityFrameworkCore;

namespace LinkedinBot.Tests.Infra.Repositories;

public class SaasBotRunRepositoryTest : IDisposable
{
    private static readonly DateTime NOW = new(2026, 12, 10, 12, 0, 0, DateTimeKind.Utc);

    private readonly SaasTestDatabase _database = new();

    public void Dispose() => _database.Dispose();

    private BotRun AddRun(long userId, BotRunStatus status, DateTime queuedAt)
    {
        using var context = _database.CreateContext(0);
        var run = new BotRun { UserId = userId, Status = status, QueuedAt = queuedAt };
        context.BotRuns.Add(run);
        context.SaveChanges();
        return run;
    }

    [Fact]
    public async Task ListRecentAsync_ShouldReturnOnlyTheCurrentUsersRuns_MostRecentFirst()
    {
        // Arrange
        var alice = _database.AddUser("alice@example.com");
        var bob = _database.AddUser("bob@example.com");
        var old = AddRun(alice, BotRunStatus.Succeeded, NOW.AddHours(-2));
        var recent = AddRun(alice, BotRunStatus.Skipped, NOW.AddHours(-1));
        AddRun(alice, BotRunStatus.DeadLetter, NOW.AddHours(-3));
        AddRun(bob, BotRunStatus.Succeeded, NOW);

        // Act
        await using var context = _database.CreateContext(alice);
        var runs = await new SaasBotRunRepository(context).ListRecentAsync(2);

        // Assert
        Assert.Equal([recent.BotRunId, old.BotRunId], runs.Select(r => r.BotRunId));
    }

    [Fact]
    public async Task GetByIdAsync_ShouldNotFindAnotherUsersRun()
    {
        // Arrange
        var alice = _database.AddUser("alice@example.com");
        var bob = _database.AddUser("bob@example.com");
        var bobRun = AddRun(bob, BotRunStatus.Queued, NOW);

        // Act
        await using var context = _database.CreateContext(alice);
        var run = await new SaasBotRunRepository(context).GetByIdAsync(bobRun.BotRunId);

        // Assert
        Assert.Null(run);
    }

    [Fact]
    public async Task UpdateAsync_ShouldNotWriteBackASearchIdClearedMeanwhile()
    {
        // Arrange (a run in progress whose search is deleted while it runs)
        var alice = _database.AddUser("alice@example.com");
        long searchId;
        await using (var context = _database.CreateContext(alice))
        {
            var search = new SearchPreference { UserId = alice, Name = "s", Keywords = "k", CreatedAt = NOW, UpdatedAt = NOW };
            context.SearchPreferences.Add(search);
            await context.SaveChangesAsync();
            searchId = search.SearchPreferenceId;
            context.BotRuns.Add(new BotRun { UserId = alice, SearchPreferenceId = searchId, Status = BotRunStatus.Running, QueuedAt = NOW });
            await context.SaveChangesAsync();
        }
        await using var jobContext = _database.CreateContext(alice);
        var repository = new SaasBotRunRepository(jobContext);
        var run = (await repository.ListRecentAsync(1)).Single();
        run = (await repository.GetByIdAsync(run.BotRunId))!;
        await using (var panelContext = _database.CreateContext(alice))
        {
            var searches = new SaasSearchPreferenceRepository(panelContext);
            await searches.DeleteAsync((await searches.GetByIdAsync(searchId))!);
        }

        // Act
        run.Status = BotRunStatus.Succeeded;
        var exception = await Record.ExceptionAsync(() => repository.UpdateAsync(run));

        // Assert
        Assert.Null(exception);
        await using var check = _database.CreateContext(alice);
        var stored = check.BotRuns.AsNoTracking().Single();
        Assert.Equal(BotRunStatus.Succeeded, stored.Status);
        Assert.Null(stored.SearchPreferenceId);
    }
}
