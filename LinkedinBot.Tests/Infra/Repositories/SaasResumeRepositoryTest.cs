using LinkedinBot.Domain.Saas.Models;
using LinkedinBot.DTO.Exceptions;
using LinkedinBot.Infra.Saas.Repositories;

namespace LinkedinBot.Tests.Infra.Repositories;

public class SaasResumeRepositoryTest : IDisposable
{
    private readonly SaasTestDatabase _database = new();

    public void Dispose() => _database.Dispose();

    private static UserResume NewResume(long userId = 0) => new()
    {
        UserId = userId,
        EncryptedFileName = "enc-name",
        StorageKey = $"users/x/resume/{Guid.NewGuid():N}.pdf",
        SizeBytes = 10,
        EncryptedExtractedText = "enc-text",
        EncryptedMarkdown = "enc-md",
        UploadedAt = DateTime.UtcNow,
        UpdatedAt = DateTime.UtcNow
    };

    [Fact]
    public async Task InsertAsync_ShouldSetTheCurrentUserAsOwner_IgnoringTheGivenUserId()
    {
        // Arrange
        var alice = _database.AddUser("alice@example.com");
        var bob = _database.AddUser("bob@example.com");
        var resume = NewResume(userId: bob);

        // Act
        await using (var context = _database.CreateContext(alice))
            await new SaasResumeRepository(context).InsertAsync(resume);

        // Assert
        Assert.True(resume.ResumeId > 0);
        Assert.Equal(alice, resume.UserId);
        await using var bobContext = _database.CreateContext(bob);
        Assert.Null(await new SaasResumeRepository(bobContext).GetAsync());
        await using var aliceContext = _database.CreateContext(alice);
        Assert.Equal(resume.ResumeId, (await new SaasResumeRepository(aliceContext).GetAsync())!.ResumeId);
    }

    [Fact]
    public async Task InsertAsync_ShouldThrowConflict_WhenTheUserAlreadyHasAResume()
    {
        // Arrange (two concurrent first uploads: both read "no resume" and insert)
        var alice = _database.AddUser("alice@example.com");
        await using (var context = _database.CreateContext(alice))
            await new SaasResumeRepository(context).InsertAsync(NewResume());

        // Act
        await using var other = _database.CreateContext(alice);
        var exception = await Record.ExceptionAsync(() => new SaasResumeRepository(other).InsertAsync(NewResume()));

        // Assert
        Assert.IsType<ConflictException>(exception);
    }

    [Fact]
    public async Task InsertAsync_ShouldRequireACurrentUser()
    {
        // Act
        await using var context = _database.CreateContext(0);
        var exception = await Record.ExceptionAsync(() => new SaasResumeRepository(context).InsertAsync(NewResume()));

        // Assert
        Assert.IsType<UnauthorizedException>(exception);
    }

    [Fact]
    public async Task UpdateAndDelete_ShouldPersist()
    {
        // Arrange
        var alice = _database.AddUser("alice@example.com");
        await using (var context = _database.CreateContext(alice))
            await new SaasResumeRepository(context).InsertAsync(NewResume());

        // Act
        await using (var context = _database.CreateContext(alice))
        {
            var repository = new SaasResumeRepository(context);
            var resume = (await repository.GetAsync())!;
            resume.EncryptedMarkdown = "enc-md-2";
            resume.MarkdownEditedByUser = true;
            await repository.UpdateAsync(resume);
        }
        UserResume? updated;
        await using (var context = _database.CreateContext(alice))
            updated = await new SaasResumeRepository(context).GetAsync();
        await using (var context = _database.CreateContext(alice))
        {
            var repository = new SaasResumeRepository(context);
            await repository.DeleteAsync((await repository.GetAsync())!);
        }

        // Assert
        Assert.Equal("enc-md-2", updated!.EncryptedMarkdown);
        Assert.True(updated.MarkdownEditedByUser);
        await using var check = _database.CreateContext(alice);
        Assert.Null(await new SaasResumeRepository(check).GetAsync());
    }
}
