using System.Data.Common;
using LinkedinBot.Domain.Saas.Models;
using LinkedinBot.DTO.Exceptions;
using LinkedinBot.Infra.Saas.AppServices;
using LinkedinBot.Infra.Saas.Data;
using LinkedinBot.Infra.Saas.Repositories;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;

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

    // ---- TryUpdateStorageStateAsync: what a bot run does at the end (the run and the user are two DbContexts) ----

    private static readonly DateTime LATER = DateTime.UtcNow.AddMinutes(10);

    private async Task<long> AddUserWithSessionAsync(string email = "alice@example.com", bool withCredentials = true)
    {
        var userId = _database.AddUser(email);
        var session = NewSession();
        if (withCredentials)
        {
            session.EncryptedEmail = "enc-email";
            session.EncryptedPassword = "enc-password";
        }
        await using var context = _database.CreateContext(userId);
        await new SaasLinkedInSessionRepository(context).InsertAsync(session);
        return userId;
    }

    /// <summary>What the run does first: reads the session (the context keeps tracking it) and takes its version.</summary>
    private static async Task<LinkedInSessionVersion> StartRunAsync(SaasDbContext runContext)
    {
        var session = (await new SaasLinkedInSessionRepository(runContext).GetAsync())!;
        return new LinkedInSessionVersion(session.LinkedInSessionId, session.UpdatedAt);
    }

    private async Task UserChangesAsync(long userId, Action<LinkedInSession> change)
    {
        await using var context = _database.CreateContext(userId);
        var repository = new SaasLinkedInSessionRepository(context);
        var session = (await repository.GetAsync())!;
        change(session);
        session.UpdatedAt = LATER;
        await repository.UpdateAsync(session);
    }

    private async Task<LinkedInSession?> ReadAsync(long userId)
    {
        await using var context = _database.CreateContext(userId);
        return await new SaasLinkedInSessionRepository(context).GetAsync();
    }

    [Fact]
    public async Task TryUpdateStorageStateAsync_ShouldKeepTheRefreshedCookies_WhenNothingChanged()
    {
        // Arrange
        var alice = await AddUserWithSessionAsync();
        var before = (await ReadAsync(alice))!;
        var expires = DateTime.UtcNow.AddDays(20);
        await using var runContext = _database.CreateContext(alice);
        var version = await StartRunAsync(runContext);

        // Act
        var kept = await new SaasLinkedInSessionRepository(runContext).TryUpdateStorageStateAsync(version, "enc-new-state", expires, 7);

        // Assert: only the cookies changed; the credentials and the creation date stay
        Assert.True(kept);
        var after = (await ReadAsync(alice))!;
        Assert.Equal(before.LinkedInSessionId, after.LinkedInSessionId);
        Assert.Equal("enc-new-state", after.EncryptedStorageState);
        Assert.Equal(7, after.CookieCount);
        Assert.Equal(expires, after.StorageStateExpiresAt);
        Assert.Equal("enc-email", after.EncryptedEmail);
        Assert.Equal("enc-password", after.EncryptedPassword);
        Assert.Equal(before.CreatedAt, after.CreatedAt);
        Assert.True(after.UpdatedAt >= before.UpdatedAt);
    }

    /// <summary>
    /// SQLite has a single date type, so only the Npgsql provider catches a "timestamp with time zone" value sent to a
    /// "timestamp without time zone" column. The command is translated for PostgreSQL but never sent.
    /// </summary>
    [Fact]
    public async Task TryUpdateStorageStateAsync_ShouldBeTranslatedForPostgres()
    {
        // Arrange
        var command = new CapturedCommand();
        var currentUser = new CurrentUserContext();
        currentUser.SetUser(1);
        await using var context = new SaasDbContext(
            new DbContextOptionsBuilder<SaasDbContext>()
                .UseNpgsql("Host=localhost;Database=unused")
                .AddInterceptors(command, new NoConnection())
                .Options,
            currentUser);

        // Act
        var kept = await new SaasLinkedInSessionRepository(context)
            .TryUpdateStorageStateAsync(new LinkedInSessionVersion(1, DateTime.UtcNow), "enc-new-state", DateTime.UtcNow, 7);

        // Assert
        Assert.True(kept);
        Assert.Contains("UPDATE saas.linkedin_sessions", command.Text);
        Assert.Contains("updated_at = @", command.Text);
    }

    private sealed class CapturedCommand : DbCommandInterceptor
    {
        public string Text { get; private set; } = string.Empty;

        public override ValueTask<InterceptionResult<int>> NonQueryExecutingAsync(
            DbCommand command, CommandEventData eventData, InterceptionResult<int> result, CancellationToken cancellationToken = default)
        {
            Text = command.CommandText;
            return ValueTask.FromResult(InterceptionResult<int>.SuppressWithResult(1));
        }
    }

    private sealed class NoConnection : DbConnectionInterceptor
    {
        public override ValueTask<InterceptionResult> ConnectionOpeningAsync(
            DbConnection connection, ConnectionEventData eventData, InterceptionResult result, CancellationToken cancellationToken = default) =>
            ValueTask.FromResult(InterceptionResult.Suppress());
    }

    [Fact]
    public async Task TryUpdateStorageStateAsync_ShouldNotRecreateTheSession_WhenTheUserDisconnected()
    {
        // Arrange
        var alice = await AddUserWithSessionAsync();
        await using var runContext = _database.CreateContext(alice);
        var version = await StartRunAsync(runContext);
        await using (var userContext = _database.CreateContext(alice))
        {
            var repository = new SaasLinkedInSessionRepository(userContext);
            await repository.DeleteAsync((await repository.GetAsync())!);
        }

        // Act
        var kept = await new SaasLinkedInSessionRepository(runContext).TryUpdateStorageStateAsync(version, "enc-old-cookies", null, 3);

        // Assert
        Assert.False(kept);
        Assert.Null(await ReadAsync(alice));
    }

    [Fact]
    public async Task TryUpdateStorageStateAsync_ShouldKeepTheUsersNewSession_WhenTheUserSentOneDuringTheRun()
    {
        // Arrange
        var alice = await AddUserWithSessionAsync();
        await using var runContext = _database.CreateContext(alice);
        var version = await StartRunAsync(runContext);
        await UserChangesAsync(alice, s => { s.EncryptedStorageState = "enc-users-new-state"; s.CookieCount = 9; });

        // Act
        var kept = await new SaasLinkedInSessionRepository(runContext).TryUpdateStorageStateAsync(version, "enc-old-cookies", null, 3);

        // Assert
        Assert.False(kept);
        var after = (await ReadAsync(alice))!;
        Assert.Equal("enc-users-new-state", after.EncryptedStorageState);
        Assert.Equal(9, after.CookieCount);
        Assert.Equal(LATER, after.UpdatedAt);
    }

    [Fact]
    public async Task TryUpdateStorageStateAsync_ShouldKeepTheReconnectedSession_WhenTheUserDisconnectedAndConnectedAgain()
    {
        // Arrange
        var alice = await AddUserWithSessionAsync();
        await using var runContext = _database.CreateContext(alice);
        var version = await StartRunAsync(runContext);
        await using (var userContext = _database.CreateContext(alice))
        {
            var repository = new SaasLinkedInSessionRepository(userContext);
            await repository.DeleteAsync((await repository.GetAsync())!);
        }
        var reconnected = NewSession();
        reconnected.EncryptedStorageState = "enc-reconnected";
        await using (var userContext = _database.CreateContext(alice))
            await new SaasLinkedInSessionRepository(userContext).InsertAsync(reconnected);

        // Act
        var kept = await new SaasLinkedInSessionRepository(runContext).TryUpdateStorageStateAsync(version, "enc-old-cookies", null, 3);

        // Assert
        Assert.False(kept);
        var after = (await ReadAsync(alice))!;
        Assert.Equal(reconnected.LinkedInSessionId, after.LinkedInSessionId);
        Assert.Equal("enc-reconnected", after.EncryptedStorageState);
    }

    [Fact]
    public async Task TryUpdateStorageStateAsync_ShouldKeepTheNewCredentials_WhenTheUserChangedThemDuringTheRun()
    {
        // Arrange
        var alice = await AddUserWithSessionAsync();
        await using var runContext = _database.CreateContext(alice);
        var version = await StartRunAsync(runContext);
        await UserChangesAsync(alice, s => { s.EncryptedEmail = "enc-new-email"; s.EncryptedPassword = "enc-new-password"; });

        // Act
        var kept = await new SaasLinkedInSessionRepository(runContext).TryUpdateStorageStateAsync(version, "enc-old-cookies", null, 3);

        // Assert: the cookies of the run are dropped and nothing the user saved is lost
        Assert.False(kept);
        var after = (await ReadAsync(alice))!;
        Assert.Equal("enc-new-email", after.EncryptedEmail);
        Assert.Equal("enc-new-password", after.EncryptedPassword);
        Assert.Equal("enc-state", after.EncryptedStorageState);
    }

    [Fact]
    public async Task TryUpdateStorageStateAsync_ShouldNotBringBackCredentialsTheUserRemovedDuringTheRun()
    {
        // Arrange
        var alice = await AddUserWithSessionAsync();
        await using var runContext = _database.CreateContext(alice);
        var version = await StartRunAsync(runContext);
        await UserChangesAsync(alice, s => { s.EncryptedEmail = null; s.EncryptedPassword = null; });

        // Act
        var kept = await new SaasLinkedInSessionRepository(runContext).TryUpdateStorageStateAsync(version, "enc-old-cookies", null, 3);

        // Assert
        Assert.False(kept);
        var after = (await ReadAsync(alice))!;
        Assert.Null(after.EncryptedEmail);
        Assert.Null(after.EncryptedPassword);
    }

    [Fact]
    public async Task TryUpdateStorageStateAsync_ShouldNotTouchAnotherUsersSession()
    {
        // Arrange
        var alice = await AddUserWithSessionAsync("alice@example.com");
        var bob = _database.AddUser("bob@example.com");
        var aliceVersion = await StartRunAsync(_database.CreateContext(alice));

        // Act: bob's run presents alice's version
        await using var bobContext = _database.CreateContext(bob);
        var kept = await new SaasLinkedInSessionRepository(bobContext).TryUpdateStorageStateAsync(aliceVersion, "enc-bobs-cookies", null, 1);

        // Assert
        Assert.False(kept);
        Assert.Equal("enc-state", (await ReadAsync(alice))!.EncryptedStorageState);
        Assert.Null(await ReadAsync(bob));
    }

    [Fact]
    public async Task TryUpdateStorageStateAsync_ShouldRequireACurrentUser()
    {
        // Act
        await using var context = _database.CreateContext(0);
        var exception = await Record.ExceptionAsync(() =>
            new SaasLinkedInSessionRepository(context).TryUpdateStorageStateAsync(new LinkedInSessionVersion(1, DateTime.UtcNow), "enc", null, 1));

        // Assert
        Assert.IsType<UnauthorizedException>(exception);
    }
}
