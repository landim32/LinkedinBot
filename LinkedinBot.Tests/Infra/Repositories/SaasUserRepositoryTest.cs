using LinkedinBot.Domain.Saas.Models;
using LinkedinBot.Infra.Saas.Repositories;

namespace LinkedinBot.Tests.Infra.Repositories;

public class SaasUserRepositoryTest : IDisposable
{
    private readonly SaasTestDatabase _database = new();

    public void Dispose() => _database.Dispose();

    [Fact]
    public async Task InsertAsync_ShouldFillUserId_AndBeFoundByEmailAndId()
    {
        // Arrange
        var user = new User { Name = "Ana", Email = "ana@example.com", PasswordHash = "hash", CreatedAt = DateTime.UtcNow };

        // Act
        await using (var context = _database.CreateContext(0))
            await new SaasUserRepository(context).InsertAsync(user);

        // Assert
        Assert.True(user.UserId > 0);
        await using var readContext = _database.CreateContext(0);
        var repository = new SaasUserRepository(readContext);
        Assert.Equal(user.UserId, (await repository.GetByEmailAsync("ana@example.com"))?.UserId);
        Assert.Equal("ana@example.com", (await repository.GetByIdAsync(user.UserId))?.Email);
        Assert.True(await repository.ExistsEmailAsync("ana@example.com"));
        Assert.False(await repository.ExistsEmailAsync("other@example.com"));
    }

    [Fact]
    public async Task GetByIdAsync_ShouldReturnNull_WhenUserDoesNotExist()
    {
        await using var context = _database.CreateContext(0);

        Assert.Null(await new SaasUserRepository(context).GetByIdAsync(999));
    }

    [Fact]
    public async Task UpdateAsync_ShouldPersistTheNewPasswordHash()
    {
        // Arrange
        var userId = _database.AddUser("bia@example.com");
        await using (var context = _database.CreateContext(0))
        {
            var repository = new SaasUserRepository(context);
            var user = (await repository.GetByIdAsync(userId))!;
            user.PasswordHash = "new-hash";

            // Act
            await repository.UpdateAsync(user);
        }

        // Assert
        await using var readContext = _database.CreateContext(0);
        Assert.Equal("new-hash", (await new SaasUserRepository(readContext).GetByIdAsync(userId))?.PasswordHash);
    }
}
