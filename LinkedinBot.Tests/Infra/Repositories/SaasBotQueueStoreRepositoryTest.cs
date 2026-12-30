using LinkedinBot.Domain.Saas.Models;
using LinkedinBot.Infra.Saas.Repositories;
using Microsoft.EntityFrameworkCore;

namespace LinkedinBot.Tests.Infra.Repositories;

public class SaasBotQueueStoreRepositoryTest : IDisposable
{
    private static readonly DateTime NOW = new(2026, 12, 10, 12, 0, 0, DateTimeKind.Utc);

    private readonly SaasTestDatabase _database = new();

    public void Dispose() => _database.Dispose();

    /// <summary>A user that can run: with a resume and a LinkedIn session.</summary>
    private long ReadyUser(string email, bool resume = true, bool session = true)
    {
        var userId = _database.AddUser(email);
        using var context = _database.CreateContext(0);
        if (resume)
            context.Resumes.Add(new UserResume
            {
                UserId = userId, EncryptedFileName = "f", StorageKey = "k", EncryptedExtractedText = "t", EncryptedMarkdown = "m",
                UploadedAt = NOW, UpdatedAt = NOW
            });
        if (session)
            context.LinkedInSessions.Add(new LinkedInSession { UserId = userId, EncryptedStorageState = "s", CreatedAt = NOW, UpdatedAt = NOW });
        context.SaveChanges();
        return userId;
    }

    private long AddSearch(long userId, DateTime? nextRunAt = null, bool enabled = true)
    {
        using var context = _database.CreateContext(0);
        var search = new SearchPreference
        {
            UserId = userId, Name = "s", Keywords = "k", Enabled = enabled, NextRunAt = nextRunAt, SearchIntervalMinutes = 15,
            CreatedAt = NOW, UpdatedAt = NOW
        };
        context.SearchPreferences.Add(search);
        context.SaveChanges();
        return search.SearchPreferenceId;
    }

    private BotRun AddRun(long userId, long? searchId, BotRunStatus status, DateTime? queuedAt = null)
    {
        using var context = _database.CreateContext(0);
        var run = new BotRun { UserId = userId, SearchPreferenceId = searchId, Status = status, QueuedAt = queuedAt ?? NOW };
        context.BotRuns.Add(run);
        context.SaveChanges();
        return run;
    }

    private async Task<List<DueSearch>> ListDueAsync(int take = 10)
    {
        // The dispatcher has no current user.
        await using var context = _database.CreateContext(0);
        return await new SaasBotQueueStoreRepository(context).ListDueAsync(NOW, take);
    }

    [Fact]
    public async Task ListDueAsync_ShouldReturnDueSearchesOfAllUsers_WithoutACurrentUser()
    {
        // Arrange
        var alice = ReadyUser("alice@example.com");
        var bob = ReadyUser("bob@example.com");
        var aliceSearch = AddSearch(alice, nextRunAt: null);
        var bobSearch = AddSearch(bob, nextRunAt: NOW.AddMinutes(-1));

        // Act
        var due = await ListDueAsync();

        // Assert
        Assert.Equal([aliceSearch, bobSearch], due.Select(d => d.SearchPreferenceId));
        Assert.Equal(alice, due[0].UserId);
        Assert.Equal(15, due[0].SearchIntervalMinutes);
    }

    [Fact]
    public async Task ListDueAsync_ShouldLeaveOut_NotDueDisabledPausedBusyAndIncompleteUsers()
    {
        // Arrange
        var notDue = ReadyUser("notdue@example.com");
        AddSearch(notDue, nextRunAt: NOW.AddMinutes(1));
        var disabled = ReadyUser("disabled@example.com");
        AddSearch(disabled, enabled: false);
        var paused = ReadyUser("paused@example.com");
        AddSearch(paused);
        await using (var context = _database.CreateContext(0))
        {
            context.BotStates.Add(new BotState { UserId = paused, Paused = true, UpdatedAt = NOW });
            await context.SaveChangesAsync();
        }
        var busy = ReadyUser("busy@example.com");
        AddRun(busy, AddSearch(busy), BotRunStatus.Retrying);
        AddSearch(ReadyUser("noresume@example.com", resume: false));
        AddSearch(ReadyUser("nosession@example.com", session: false));
        var ok = ReadyUser("ok@example.com");
        var okSearch = AddSearch(ok);
        AddRun(ok, okSearch, BotRunStatus.Succeeded); // finished runs do not block

        // Act
        var due = await ListDueAsync();

        // Assert
        var single = Assert.Single(due);
        Assert.Equal(okSearch, single.SearchPreferenceId);
    }

    [Fact]
    public async Task ListDueAsync_ShouldLeaveOutAUserWhoLostTheLinkedInAccess()
    {
        var alice = ReadyUser("alice@example.com");
        AddSearch(alice);
        await using (var context = _database.CreateContext(0))
        {
            context.BotStates.Add(new BotState { UserId = alice, AccessLostAt = NOW, UpdatedAt = NOW });
            await context.SaveChangesAsync();
        }

        await using var check = _database.CreateContext(0);
        Assert.Empty(await new SaasBotQueueStoreRepository(check).ListDueAsync(NOW, 10));
    }

    [Fact]
    public async Task ListDueAsync_ShouldLeaveOutOnlyTheUserStillWaitingAfterAnUnconfirmedAccess()
    {
        // Arrange
        var waiting = ReadyUser("waiting@example.com");
        AddSearch(waiting);
        var waited = ReadyUser("waited@example.com");
        var waitedSearch = AddSearch(waited);
        var otherSearch = AddSearch(ReadyUser("other@example.com"));
        await using (var context = _database.CreateContext(0))
        {
            context.BotStates.Add(new BotState { UserId = waiting, UnconfirmedRuns = 1, AccessRetryAt = NOW.AddMinutes(1), UpdatedAt = NOW });
            context.BotStates.Add(new BotState { UserId = waited, UnconfirmedRuns = 1, AccessRetryAt = NOW, UpdatedAt = NOW });
            await context.SaveChangesAsync();
        }

        // Act
        var due = await ListDueAsync();

        // Assert
        Assert.Equal([waitedSearch, otherSearch], due.Select(d => d.SearchPreferenceId).Order());
    }

    [Fact]
    public async Task ListDueAsync_ShouldReturnOneSearchPerUser_UpToTheLimit()
    {
        // Arrange
        var alice = ReadyUser("alice@example.com");
        var first = AddSearch(alice, nextRunAt: NOW.AddMinutes(-10));
        AddSearch(alice, nextRunAt: NOW.AddMinutes(-5));
        AddSearch(ReadyUser("bob@example.com"));
        AddSearch(ReadyUser("carol@example.com"));

        // Act
        var due = await ListDueAsync(take: 2);

        // Assert
        Assert.Equal(2, due.Count);
        Assert.Equal(due.Count, due.Select(d => d.UserId).Distinct().Count());
        Assert.DoesNotContain(due, d => d.UserId == alice && d.SearchPreferenceId != first);
    }

    [Fact]
    public async Task TryAddRunAsync_ShouldRefuseASecondActiveRunOfTheSameUser()
    {
        // Arrange
        var alice = ReadyUser("alice@example.com");
        var search = AddSearch(alice);
        await using var context = _database.CreateContext(0);
        var repository = new SaasBotQueueStoreRepository(context);
        var first = new BotRun { UserId = alice, SearchPreferenceId = search, QueuedAt = NOW };
        var second = new BotRun { UserId = alice, SearchPreferenceId = search, QueuedAt = NOW };

        // Act
        var addedFirst = await repository.TryAddRunAsync(first);
        var addedSecond = await repository.TryAddRunAsync(second);

        // Assert
        Assert.True(addedFirst);
        Assert.True(first.BotRunId > 0);
        Assert.False(addedSecond);
        Assert.Equal(0, second.BotRunId);
        Assert.Equal(EntityState.Detached, context.Entry(second).State);
    }

    [Fact]
    public async Task TryAddRunAsync_ShouldDetachTheRunAndRethrow_OnAnyOtherFailure_AndKeepTheContextUsable()
    {
        // Arrange (the search was deleted between ListDueAsync and the insert: the foreign key refuses the run)
        var alice = ReadyUser("alice@example.com");
        var bob = ReadyUser("bob@example.com");
        var bobSearch = AddSearch(bob);
        await using var context = _database.CreateContext(0);
        var repository = new SaasBotQueueStoreRepository(context);
        var orphan = new BotRun { UserId = alice, SearchPreferenceId = 999_999, QueuedAt = NOW };
        var next = new BotRun { UserId = bob, SearchPreferenceId = bobSearch, QueuedAt = NOW };

        // Act
        var exception = await Record.ExceptionAsync(() => repository.TryAddRunAsync(orphan));
        var addedNext = await repository.TryAddRunAsync(next);

        // Assert (the error still reaches the caller, but the failed run is not left pending in the shared context)
        Assert.IsAssignableFrom<DbUpdateException>(exception);
        Assert.Equal(EntityState.Detached, context.Entry(orphan).State);
        Assert.Equal(0, orphan.BotRunId);
        Assert.True(addedNext);
        await using var check = _database.CreateContext(0);
        var saved = Assert.Single(check.BotRuns.IgnoreQueryFilters().AsNoTracking().ToList());
        Assert.Equal(bob, saved.UserId);
    }

    [Fact]
    public async Task DeleteRunAsync_ShouldDetachTheRunAndRethrow_OnFailure_AndKeepTheContextUsable()
    {
        // Arrange (a run that is not in the database: the delete affects no row)
        var alice = ReadyUser("alice@example.com");
        var search = AddSearch(alice);
        await using var context = _database.CreateContext(0);
        var repository = new SaasBotQueueStoreRepository(context);
        var missing = new BotRun { BotRunId = 12_345, UserId = alice, SearchPreferenceId = search, QueuedAt = NOW };
        var next = new BotRun { UserId = alice, SearchPreferenceId = search, QueuedAt = NOW };

        // Act
        var exception = await Record.ExceptionAsync(() => repository.DeleteRunAsync(missing));
        var addedNext = await repository.TryAddRunAsync(next);

        // Assert
        Assert.IsAssignableFrom<DbUpdateException>(exception);
        Assert.Equal(EntityState.Detached, context.Entry(missing).State);
        Assert.True(addedNext);
    }

    [Fact]
    public async Task TryAddRunAsync_ShouldAllowANewRun_OnceThePreviousOneEnded()
    {
        // Arrange
        var alice = ReadyUser("alice@example.com");
        var search = AddSearch(alice);
        AddRun(alice, search, BotRunStatus.DeadLetter);
        AddRun(alice, search, BotRunStatus.Skipped);

        // Act
        await using var context = _database.CreateContext(0);
        var added = await new SaasBotQueueStoreRepository(context).TryAddRunAsync(new BotRun { UserId = alice, SearchPreferenceId = search, QueuedAt = NOW });

        // Assert
        Assert.True(added);
    }

    [Fact]
    public async Task UpdateAndDeleteRunAsync_ShouldPersist()
    {
        // Arrange
        var alice = ReadyUser("alice@example.com");
        var search = AddSearch(alice);
        await using var context = _database.CreateContext(0);
        var repository = new SaasBotQueueStoreRepository(context);
        var kept = new BotRun { UserId = alice, SearchPreferenceId = search, QueuedAt = NOW };
        await repository.TryAddRunAsync(kept);

        // Act
        kept.JobId = "42";
        await repository.UpdateRunAsync(kept);
        kept.Status = BotRunStatus.Succeeded;
        await repository.UpdateRunAsync(kept);
        var removed = new BotRun { UserId = alice, SearchPreferenceId = search, QueuedAt = NOW };
        await repository.TryAddRunAsync(removed);
        await repository.DeleteRunAsync(removed);

        // Assert
        await using var check = _database.CreateContext(alice);
        var run = Assert.Single(check.BotRuns.AsNoTracking().ToList());
        Assert.Equal("42", run.JobId);
    }

    [Fact]
    public async Task SetNextRunAsync_ShouldUpdateTheSearchOfAnyUser()
    {
        // Arrange
        var alice = ReadyUser("alice@example.com");
        var search = AddSearch(alice);

        // Act
        await using (var context = _database.CreateContext(0))
            await new SaasBotQueueStoreRepository(context).SetNextRunAsync(search, NOW.AddMinutes(15));

        // Assert
        await using var check = _database.CreateContext(alice);
        Assert.Equal(NOW.AddMinutes(15), check.SearchPreferences.AsNoTracking().Single().NextRunAt);
    }

    [Fact]
    public async Task AbandonStaleRunsAsync_ShouldMoveOldActiveRunsToDeadLetter()
    {
        // Arrange
        var alice = ReadyUser("alice@example.com");
        var bob = ReadyUser("bob@example.com");
        var carol = ReadyUser("carol@example.com");
        var stale = AddRun(alice, AddSearch(alice), BotRunStatus.Running, queuedAt: NOW.AddHours(-5));
        var recent = AddRun(bob, AddSearch(bob), BotRunStatus.Queued, queuedAt: NOW.AddMinutes(-5));
        var finished = AddRun(carol, AddSearch(carol), BotRunStatus.Succeeded, queuedAt: NOW.AddHours(-5));

        // Act
        int count;
        await using (var context = _database.CreateContext(0))
            count = await new SaasBotQueueStoreRepository(context).AbandonStaleRunsAsync(NOW.AddHours(-1), NOW);

        // Assert
        Assert.Equal(1, count);
        await using var check = _database.CreateContext(0);
        var runs = check.BotRuns.IgnoreQueryFilters().AsNoTracking().ToDictionary(r => r.BotRunId);
        Assert.Equal(BotRunStatus.DeadLetter, runs[stale.BotRunId].Status);
        Assert.Equal(BotRun.REASON_ABANDONED, runs[stale.BotRunId].Reason);
        Assert.Equal(NOW, runs[stale.BotRunId].FinishedAt);
        Assert.Equal(BotRunStatus.Queued, runs[recent.BotRunId].Status);
        Assert.Equal(BotRunStatus.Succeeded, runs[finished.BotRunId].Status);
    }
}
