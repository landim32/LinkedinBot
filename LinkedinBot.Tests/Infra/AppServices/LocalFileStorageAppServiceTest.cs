using LinkedinBot.DTO.Models;
using LinkedinBot.Infra.Saas.AppServices;
using Microsoft.Extensions.Options;

namespace LinkedinBot.Tests.Infra.AppServices;

public class LocalFileStorageAppServiceTest : IDisposable
{
    private readonly string _root = Path.Combine(Path.GetTempPath(), $"linkedinbot-storage-{Guid.NewGuid():N}");

    public void Dispose()
    {
        if (Directory.Exists(_root))
            Directory.Delete(_root, recursive: true);
    }

    private LocalFileStorageAppService Create(string localPath) =>
        new(Options.Create(new FileStorageSettings { LocalPath = localPath }));

    [Fact]
    public async Task SaveAsync_ShouldWriteReadAndDeleteTheFile()
    {
        // Arrange
        var sut = Create(_root);

        // Act
        await sut.SaveAsync("users/5/resume/a.pdf", new MemoryStream([1, 2, 3]));
        byte[] read;
        await using (var stream = await sut.OpenReadAsync("users/5/resume/a.pdf"))
        {
            using var buffer = new MemoryStream();
            await stream!.CopyToAsync(buffer);
            read = buffer.ToArray();
        }
        await sut.DeleteAsync("users/5/resume/a.pdf");

        // Assert
        Assert.Equal([1, 2, 3], read);
        Assert.Null(await sut.OpenReadAsync("users/5/resume/a.pdf"));
        Assert.Empty(Directory.GetFiles(_root, "*.tmp", SearchOption.AllDirectories));
    }

    [Fact]
    public async Task Resolve_ShouldWork_WhenLocalPathEndsWithASeparator()
    {
        // Arrange
        var sut = Create(_root + Path.DirectorySeparatorChar);

        // Act
        await sut.SaveAsync("users/5/resume/a.pdf", new MemoryStream([1]));

        // Assert
        Assert.True(File.Exists(Path.Combine(_root, "users", "5", "resume", "a.pdf")));
    }

    [Theory]
    [InlineData("../outside.pdf")]
    [InlineData("users/../../outside.pdf")]
    [InlineData("/etc/passwd")]
    [InlineData("")]
    public void Resolve_ShouldRejectKeysOutsideTheRoot(string key)
    {
        // Arrange
        var sut = Create(_root);

        // Act + Assert
        Assert.Throws<ArgumentException>(() => sut.Resolve(key));
    }

    [Fact]
    public async Task DeleteAsync_ShouldIgnoreMissingFiles()
    {
        // Act
        var exception = await Record.ExceptionAsync(() => Create(_root).DeleteAsync("users/5/resume/missing.pdf"));

        // Assert
        Assert.Null(exception);
    }
}
