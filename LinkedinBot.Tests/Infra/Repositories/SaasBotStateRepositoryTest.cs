using LinkedinBot.DTO.Models;
using LinkedinBot.Domain.Saas.Models;
using LinkedinBot.DTO.Exceptions;
using LinkedinBot.Infra.Saas.Repositories;

namespace LinkedinBot.Tests.Infra.Repositories;

public class SaasBotStateRepositoryTest : IDisposable
{
    private readonly SaasTestDatabase _database = new();

    public void Dispose() => _database.Dispose();

    private static BotState NewState(long userId = 0) => new() { UserId = userId, Paused = true, PausedAt = DateTime.UtcNow, UpdatedAt = DateTime.UtcNow };

    [Fact]
    public async Task InsertAsync_ShouldSetTheCurrentUserAsOwner_AndHideItFromOtherUsers()
    {
        // Arrange
        var alice = _database.AddUser("alice@example.com");
        var bob = _database.AddUser("bob@example.com");
        var state = NewState(userId: bob);

        // Act
        await using (var context = _database.CreateContext(alice))
            await new SaasBotStateRepository(context).InsertAsync(state);

        // Assert
        Assert.True(state.BotStateId > 0);
        Assert.Equal(alice, state.UserId);
        await using var bobContext = _database.CreateContext(bob);
        Assert.Null(await new SaasBotStateRepository(bobContext).GetAsync());
        await using var aliceContext = _database.CreateContext(alice);
        Assert.True((await new SaasBotStateRepository(aliceContext).GetAsync())!.Paused);
    }

    [Fact]
    public async Task InsertAsync_ShouldThrowConflict_WhenTheUserAlreadyHasAState()
    {
        // Arrange
        var alice = _database.AddUser("alice@example.com");
        await using (var context = _database.CreateContext(alice))
            await new SaasBotStateRepository(context).InsertAsync(NewState());

        // Act
        await using var other = _database.CreateContext(alice);
        var exception = await Record.ExceptionAsync(() => new SaasBotStateRepository(other).InsertAsync(NewState()));

        // Assert
        Assert.IsType<ConflictException>(exception);
    }

    [Fact]
    public async Task InsertAsync_ShouldRequireACurrentUser()
    {
        // Act
        await using var context = _database.CreateContext(0);
        var exception = await Record.ExceptionAsync(() => new SaasBotStateRepository(context).InsertAsync(NewState()));

        // Assert
        Assert.IsType<UnauthorizedException>(exception);
    }

    [Fact]
    public async Task UpdateAsync_ShouldPersist()
    {
        // Arrange
        var alice = _database.AddUser("alice@example.com");
        await using (var context = _database.CreateContext(alice))
            await new SaasBotStateRepository(context).InsertAsync(NewState());

        // Act
        await using (var context = _database.CreateContext(alice))
        {
            var repository = new SaasBotStateRepository(context);
            var state = (await repository.GetAsync())!;
            state.Paused = false;
            state.PausedAt = null;
            await repository.UpdateAsync(state);
        }

        // Assert
        await using var check = _database.CreateContext(alice);
        var stored = (await new SaasBotStateRepository(check).GetAsync())!;
        Assert.False(stored.Paused);
        Assert.Null(stored.PausedAt);
    }

    private static readonly DateTime NOW = new(2026, 12, 28, 12, 0, 0);

    private (long UserId, LinkedInSessionVersion Version) UserWithSession(string email)
    {
        var userId = _database.AddUser(email);
        using var context = _database.CreateContext(userId);
        var session = new LinkedInSession { UserId = userId, EncryptedStorageState = "x", CreatedAt = NOW, UpdatedAt = NOW };
        context.LinkedInSessions.Add(session);
        context.SaveChanges();
        return (userId, new LinkedInSessionVersion(session.LinkedInSessionId, NOW));
    }

    private async Task<T> As<T>(long userId, Func<SaasBotStateRepository, Task<T>> action)
    {
        await using var context = _database.CreateContext(userId);
        return await action(new SaasBotStateRepository(context));
    }

    private Task<BotState?> StateOf(long userId) => As(userId, r => r.GetAsync());

    private Task<bool> Lose(long userId, LinkedInSessionVersion version,
        LinkedInAccess reason = LinkedInAccess.SessionExpired, DateTime? now = null) =>
        As(userId, r => r.TryRecordAccessLostAsync(version, reason, now ?? NOW));

    private Task<bool> Clear(long userId) => As(userId, async r =>
    {
        await r.ClearAccessLostAsync(NOW);
        return true;
    });

    [Fact]
    public async Task TryRecordAccessLostAsync_ShouldCreateTheRow_WithoutPausingByTheUser()
    {
        var (alice, version) = UserWithSession("alice@example.com");

        Assert.True(await Lose(alice, version));

        var state = (await StateOf(alice))!;
        Assert.False(state.Paused);
        Assert.Equal(NOW, state.AccessLostAt);
        Assert.Equal(LinkedInAccess.SessionExpired, state.AccessLostReason);
        Assert.True(state.IsStopped);
    }

    [Fact]
    public async Task TryRecordAccessLostAsync_ShouldKeepTheUsersPause_AndTheFirstLoss()
    {
        var (alice, version) = UserWithSession("alice@example.com");
        await As(alice, async r => { await r.InsertAsync(NewState()); return true; });

        await Lose(alice, version);
        await Lose(alice, version, LinkedInAccess.LoginRefused, NOW.AddHours(1));

        var state = (await StateOf(alice))!;
        Assert.True(state.Paused);
        Assert.Equal(NOW, state.AccessLostAt);
        Assert.Equal(LinkedInAccess.SessionExpired, state.AccessLostReason);
    }

    [Fact]
    public async Task TryRecordAccessLostAsync_ShouldDiscard_WhenTheSessionWasReplaced()
    {
        var (alice, version) = UserWithSession("alice@example.com");

        var recorded = await Lose(alice, version with { UpdatedAt = NOW.AddMinutes(-1) });

        Assert.False(recorded);
        Assert.Null(await StateOf(alice));
    }

    [Fact]
    public async Task TryRecordAccessLostAsync_ShouldNotTouchAnotherUsersSession()
    {
        var (_, aliceVersion) = UserWithSession("alice@example.com");
        var (bob, _) = UserWithSession("bob@example.com");

        Assert.False(await Lose(bob, aliceVersion));
        Assert.Null(await StateOf(bob));
    }

    [Fact]
    public async Task RecordUnconfirmedAsync_ShouldStopOnlyAtTheThirdRunInARow()
    {
        var (alice, version) = UserWithSession("alice@example.com");
        Task<bool> Count() => As(alice, r => r.RecordUnconfirmedAsync(version, 3, NOW));

        Assert.False(await Count());
        Assert.False(await Count());
        await As(alice, async r => { await r.ResetUnconfirmedAsync(); return true; });
        Assert.False(await Count());
        Assert.False(await Count());
        Assert.True(await Count());

        var state = (await StateOf(alice))!;
        Assert.Equal(LinkedInAccess.Unconfirmed, state.AccessLostReason);
        Assert.Equal(0, state.UnconfirmedRuns);
    }

    [Fact]
    public async Task ClearAccessLostAsync_ShouldKeepTheUsersPause_AndCreateNoRow()
    {
        var (alice, version) = UserWithSession("alice@example.com");
        var (bob, bobVersion) = UserWithSession("bob@example.com");
        await As(alice, async r => { await r.InsertAsync(NewState()); return true; });
        await Lose(alice, version);
        await Lose(bob, bobVersion);
        var carol = _database.AddUser("carol@example.com");

        await Clear(alice);
        await Clear(carol);

        var state = (await StateOf(alice))!;
        Assert.True(state.Paused);
        Assert.Null(state.AccessLostAt);
        Assert.NotNull((await StateOf(bob))!.AccessLostAt);
        Assert.Null(await StateOf(carol));
    }

    [Fact]
    public async Task UpdateAsync_ShouldNotEraseALossRecordedAfterTheStateWasRead()
    {
        var (alice, version) = UserWithSession("alice@example.com");
        await As(alice, async r => { await r.InsertAsync(NewState()); return true; });
        await using var context = _database.CreateContext(alice);
        var sut = new SaasBotStateRepository(context);
        var state = (await sut.GetAsync())!;

        await Lose(alice, version);
        state.Paused = false;
        await sut.UpdateAsync(state);

        var stored = (await StateOf(alice))!;
        Assert.False(stored.Paused);
        Assert.NotNull(stored.AccessLostAt);
    }

    [Fact]
    public async Task ALateReportOfTheOldSession_ShouldNotStopTheBotAgain_AfterTheUserReconnected()
    {
        // Arrange: the run started with the old version; the user reconnects and the stop is cleared
        var (alice, version) = UserWithSession("alice@example.com");
        await Lose(alice, version);
        await using (var context = _database.CreateContext(alice))
        {
            var session = context.LinkedInSessions.Single();
            session.UpdatedAt = NOW.AddMinutes(1);
            await context.SaveChangesAsync();
        }
        await Clear(alice);

        // Act
        var recorded = await Lose(alice, version);

        // Assert
        Assert.False(recorded);
        Assert.Null((await StateOf(alice))!.AccessLostAt);
    }
}
