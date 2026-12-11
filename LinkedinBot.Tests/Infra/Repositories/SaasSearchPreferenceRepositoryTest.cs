using LinkedinBot.Domain.Saas.Models;
using LinkedinBot.DTO.Exceptions;
using LinkedinBot.Infra.Saas.Repositories;
using Microsoft.EntityFrameworkCore;
using Npgsql;

namespace LinkedinBot.Tests.Infra.Repositories;

public class SaasSearchPreferenceRepositoryTest : IDisposable
{
    private readonly SaasTestDatabase _database = new();

    public void Dispose() => _database.Dispose();

    private static SearchPreference NewPreference(string name = "Backend", long userId = 0) => new()
    {
        UserId = userId,
        Name = name,
        Keywords = ".NET",
        CreatedAt = DateTime.UtcNow,
        UpdatedAt = DateTime.UtcNow
    };

    [Fact]
    public async Task InsertWithinLimitAsync_ShouldSetTheCurrentUserAsOwner_IgnoringTheGivenUserId()
    {
        // Arrange
        var alice = _database.AddUser("alice@example.com");
        var bob = _database.AddUser("bob@example.com");
        var preference = NewPreference(userId: bob);

        // Act
        bool inserted;
        await using (var context = _database.CreateContext(alice))
            inserted = await new SaasSearchPreferenceRepository(context).InsertWithinLimitAsync(preference, 10);

        // Assert
        Assert.True(inserted);
        Assert.True(preference.SearchPreferenceId > 0);
        Assert.Equal(alice, preference.UserId);
        await using var aliceContext = _database.CreateContext(alice);
        Assert.Single(await new SaasSearchPreferenceRepository(aliceContext).ListAsync());
    }

    [Fact]
    public async Task InsertWithinLimitAsync_ShouldRefuse_WhenTheUserReachedTheLimit()
    {
        // Arrange
        var alice = _database.AddUser("alice@example.com");
        var bob = _database.AddUser("bob@example.com");
        await using (var context = _database.CreateContext(alice))
        {
            var repository = new SaasSearchPreferenceRepository(context);
            for (var i = 0; i < 2; i++)
                Assert.True(await repository.InsertWithinLimitAsync(NewPreference($"s{i}"), 2));
        }

        // Act
        bool aliceThird, bobFirst;
        await using (var context = _database.CreateContext(alice))
            aliceThird = await new SaasSearchPreferenceRepository(context).InsertWithinLimitAsync(NewPreference(), 2);
        await using (var context = _database.CreateContext(bob))
            bobFirst = await new SaasSearchPreferenceRepository(context).InsertWithinLimitAsync(NewPreference(), 2);

        // Assert
        Assert.False(aliceThird);
        Assert.True(bobFirst);
        await using var aliceContext = _database.CreateContext(alice);
        Assert.Equal(2, (await new SaasSearchPreferenceRepository(aliceContext).ListAsync()).Count);
    }

    [Fact]
    public async Task InsertWithinLimitAsync_ShouldThrowUnauthorized_WithoutCurrentUser()
    {
        // Arrange
        await using var context = _database.CreateContext(0);

        // Act + Assert
        await Assert.ThrowsAsync<UnauthorizedException>(
            () => new SaasSearchPreferenceRepository(context).InsertWithinLimitAsync(NewPreference(), 10));
    }

    [Fact]
    public async Task GetByIdAsync_ShouldNotFindAnotherUsersSearch()
    {
        // Arrange
        var alice = _database.AddUser("alice@example.com");
        var bob = _database.AddUser("bob@example.com");
        var preference = NewPreference();
        await using (var context = _database.CreateContext(alice))
            await new SaasSearchPreferenceRepository(context).InsertWithinLimitAsync(preference, 10);

        // Act
        await using var bobContext = _database.CreateContext(bob);
        var bobRepository = new SaasSearchPreferenceRepository(bobContext);
        var asBob = await bobRepository.GetByIdAsync(preference.SearchPreferenceId);
        var bobList = await bobRepository.ListAsync();

        // Assert
        Assert.Null(asBob);
        Assert.Empty(bobList);
    }

    [Fact]
    public async Task UpdateAsync_And_DeleteAsync_ShouldPersist()
    {
        // Arrange
        var alice = _database.AddUser("alice@example.com");
        var preference = NewPreference();
        await using (var context = _database.CreateContext(alice))
            await new SaasSearchPreferenceRepository(context).InsertWithinLimitAsync(preference, 10);

        // Act: update (including Enabled=false, which must not fall back to the DEFAULT true)
        await using (var context = _database.CreateContext(alice))
        {
            var repository = new SaasSearchPreferenceRepository(context);
            var stored = (await repository.GetByIdAsync(preference.SearchPreferenceId))!;
            stored.Name = "Renamed";
            stored.Enabled = false;
            await repository.UpdateAsync(stored);
        }

        // Assert
        await using (var context = _database.CreateContext(alice))
        {
            var repository = new SaasSearchPreferenceRepository(context);
            var stored = (await repository.GetByIdAsync(preference.SearchPreferenceId))!;
            Assert.Equal("Renamed", stored.Name);
            Assert.False(stored.Enabled);

            // Act: delete
            await repository.DeleteAsync(stored);
        }

        await using var readContext = _database.CreateContext(alice);
        Assert.Empty(await new SaasSearchPreferenceRepository(readContext).ListAsync());
    }

    [Fact]
    public async Task InsertWithinLimitAsync_ShouldKeepEnabledFalse()
    {
        // Arrange
        var alice = _database.AddUser("alice@example.com");
        var preference = NewPreference();
        preference.Enabled = false;

        // Act
        await using (var context = _database.CreateContext(alice))
            await new SaasSearchPreferenceRepository(context).InsertWithinLimitAsync(preference, 10);

        // Assert
        await using var readContext = _database.CreateContext(alice);
        var stored = await readContext.SearchPreferences.AsNoTracking().SingleAsync();
        Assert.False(stored.Enabled);
    }

    [Fact]
    public async Task ListAsync_ShouldReturnOldestFirst()
    {
        // Arrange
        var alice = _database.AddUser("alice@example.com");
        await using (var context = _database.CreateContext(alice))
        {
            var repository = new SaasSearchPreferenceRepository(context);
            var newer = NewPreference("newer");
            newer.CreatedAt = new DateTime(2026, 12, 2, 0, 0, 0, DateTimeKind.Utc);
            var older = NewPreference("older");
            older.CreatedAt = new DateTime(2026, 12, 1, 0, 0, 0, DateTimeKind.Utc);
            await repository.InsertWithinLimitAsync(newer, 10);
            await repository.InsertWithinLimitAsync(older, 10);
        }

        // Act
        await using var readContext = _database.CreateContext(alice);
        var list = await new SaasSearchPreferenceRepository(readContext).ListAsync();

        // Assert
        Assert.Equal(["older", "newer"], list.Select(p => p.Name));
    }

    [Fact]
    public void IsSerializationFailure_ShouldRecognizePostgresSerializationErrors()
    {
        // Arrange
        var serialization = new PostgresException("could not serialize access", "ERROR", "ERROR", PostgresErrorCodes.SerializationFailure);
        var unique = new PostgresException("duplicate key", "ERROR", "ERROR", PostgresErrorCodes.UniqueViolation);

        // Assert
        Assert.True(SaasSearchPreferenceRepository.IsSerializationFailure(serialization));
        Assert.True(SaasSearchPreferenceRepository.IsSerializationFailure(new DbUpdateException("save", serialization)));
        Assert.False(SaasSearchPreferenceRepository.IsSerializationFailure(new DbUpdateException("save", unique)));
        Assert.False(SaasSearchPreferenceRepository.IsSerializationFailure(new InvalidOperationException()));
    }

    [Fact]
    public async Task DeleteAsync_ShouldKeepTheSearchsBotRunsAsHistory()
    {
        // Arrange
        var alice = _database.AddUser("alice@example.com");
        var preference = NewPreference();
        await using (var context = _database.CreateContext(alice))
        {
            await new SaasSearchPreferenceRepository(context).InsertWithinLimitAsync(preference, 10);
            context.BotRuns.Add(new BotRun
            {
                UserId = alice, SearchPreferenceId = preference.SearchPreferenceId, Status = BotRunStatus.Succeeded, QueuedAt = DateTime.UtcNow
            });
            await context.SaveChangesAsync();
        }

        // Act
        await using (var context = _database.CreateContext(alice))
        {
            var repository = new SaasSearchPreferenceRepository(context);
            await repository.DeleteAsync((await repository.GetByIdAsync(preference.SearchPreferenceId))!);
        }

        // Assert
        await using var check = _database.CreateContext(alice);
        Assert.Empty(check.SearchPreferences.ToList());
        var run = Assert.Single(check.BotRuns.AsNoTracking().ToList());
        Assert.Null(run.SearchPreferenceId);
        Assert.Equal(BotRunStatus.Succeeded, run.Status);
    }

    [Fact]
    public async Task DeleteAsync_ShouldKeepTheSearchsJobsAsHistory()
    {
        // Arrange
        var alice = _database.AddUser("alice@example.com");
        var preference = NewPreference();
        var now = DateTime.UtcNow;
        await using (var context = _database.CreateContext(alice))
        {
            await new SaasSearchPreferenceRepository(context).InsertWithinLimitAsync(preference, 10);
            context.UserJobs.Add(new UserJob
            {
                UserId = alice, SearchPreferenceId = preference.SearchPreferenceId, JobUrl = "https://jobs/1", Title = "Dev",
                Company = "ACME", Location = "Remote", Status = JobStatus.Applied, FoundAt = now, UpdatedAt = now
            });
            await context.SaveChangesAsync();
        }

        // Act
        await using (var context = _database.CreateContext(alice))
        {
            var repository = new SaasSearchPreferenceRepository(context);
            await repository.DeleteAsync((await repository.GetByIdAsync(preference.SearchPreferenceId))!);
        }

        // Assert
        await using var check = _database.CreateContext(alice);
        var job = Assert.Single(check.UserJobs.AsNoTracking().ToList());
        Assert.Null(job.SearchPreferenceId);
        Assert.Equal(JobStatus.Applied, job.Status);
    }
}
