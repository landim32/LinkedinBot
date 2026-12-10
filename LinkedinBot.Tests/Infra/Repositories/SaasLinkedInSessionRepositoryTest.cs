using LinkedinBot.Domain.Saas.Models;
using LinkedinBot.DTO.Exceptions;
using LinkedinBot.Infra.Saas.Repositories;

namespace LinkedinBot.Tests.Infra.Repositories;

public class SaasLinkedInSessionRepositoryTest : IDisposable
{
    private readonly SaasTestDatabase _database = new();

    public void Dispose() => _database.Dispose();

    private static LinkedInSession NewSession(long userId = 0) => new()
    {
        UserId = userId,
        EncryptedStorageState = "enc-state",
        CookieCount = 3,
        CreatedAt = DateTime.UtcNow,
        UpdatedAt = DateTime.UtcNow
    };

    [Fact]
    public async Task InsertAsync_ShouldSetTheCurrentUserAsOwner_AndHideItFromOtherUsers()
    {
        // Arrange
        var alice = _database.AddUser("alice@example.com");
        var bob = _database.AddUser("bob@example.com");
        var session = NewSession(userId: bob);

        // Act
        await using (var context = _database.CreateContext(alice))
            await new SaasLinkedInSessionRepository(context).InsertAsync(session);

        // Assert
        Assert.True(session.LinkedInSessionId > 0);
        Assert.Equal(alice, session.UserId);
        await using var bobContext = _database.CreateContext(bob);
        Assert.Null(await new SaasLinkedInSessionRepository(bobContext).GetAsync());
        await using var aliceContext = _database.CreateContext(alice);
        Assert.Equal("enc-state", (await new SaasLinkedInSessionRepository(aliceContext).GetAsync())!.EncryptedStorageState);
    }

    [Fact]
    public async Task InsertAsync_ShouldThrowConflict_WhenTheUserAlreadyHasASession()
    {
        // Arrange (two concurrent first saves: both read "no session" and insert)
        var alice = _database.AddUser("alice@example.com");
        await using (var context = _database.CreateContext(alice))
            await new SaasLinkedInSessionRepository(context).InsertAsync(NewSession());

        // Act
        await using var other = _database.CreateContext(alice);
        var exception = await Record.ExceptionAsync(() => new SaasLinkedInSessionRepository(other).InsertAsync(NewSession()));

        // Assert
        Assert.IsType<ConflictException>(exception);
    }

    [Fact]
    public async Task InsertAsync_ShouldRequireACurrentUser()
    {
        // Act
        await using var context = _database.CreateContext(0);
        var exception = await Record.ExceptionAsync(() => new SaasLinkedInSessionRepository(context).InsertAsync(NewSession()));

        // Assert
        Assert.IsType<UnauthorizedException>(exception);
    }

    [Fact]
    public async Task UpdateAndDelete_ShouldPersist()
    {
        // Arrange
        var alice = _database.AddUser("alice@example.com");
        await using (var context = _database.CreateContext(alice))
            await new SaasLinkedInSessionRepository(context).InsertAsync(NewSession());

        // Act
        await using (var context = _database.CreateContext(alice))
        {
            var repository = new SaasLinkedInSessionRepository(context);
            var session = (await repository.GetAsync())!;
            session.EncryptedEmail = "enc-email";
            session.EncryptedPassword = "enc-password";
            await repository.UpdateAsync(session);
        }
        LinkedInSession? updated;
        await using (var context = _database.CreateContext(alice))
            updated = await new SaasLinkedInSessionRepository(context).GetAsync();
        await using (var context = _database.CreateContext(alice))
        {
            var repository = new SaasLinkedInSessionRepository(context);
            await repository.DeleteAsync((await repository.GetAsync())!);
        }

        // Assert
        Assert.Equal("enc-email", updated!.EncryptedEmail);
        Assert.Equal("enc-password", updated.EncryptedPassword);
        await using var check = _database.CreateContext(alice);
        Assert.Null(await new SaasLinkedInSessionRepository(check).GetAsync());
    }
}
