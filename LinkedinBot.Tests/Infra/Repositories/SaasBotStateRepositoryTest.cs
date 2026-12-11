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
}
