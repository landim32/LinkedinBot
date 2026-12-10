using System.Security.Cryptography;
using LinkedinBot.DTO.Exceptions;
using LinkedinBot.Infra.Saas.AppServices;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.AspNetCore.DataProtection.KeyManagement;
using Microsoft.Extensions.DependencyInjection;

namespace LinkedinBot.Tests.Infra.AppServices;

public class UserDataProtectorTest
{
    private readonly UserDataProtector _sut = new(new EphemeralDataProtectionProvider());

    [Fact]
    public void Protect_ShouldRoundTripText_WithoutKeepingThePlaintext()
    {
        // Act
        var encrypted = _sut.Protect(5, "resume.markdown", "# Maria Silva");

        // Assert
        Assert.DoesNotContain("Maria", encrypted);
        Assert.Equal("# Maria Silva", _sut.Unprotect(5, "resume.markdown", encrypted));
    }

    [Fact]
    public void Protect_ShouldRoundTripBytes()
    {
        // Arrange
        byte[] pdf = [0x25, 0x50, 0x44, 0x46, 0x2D, 1, 2, 3];

        // Act
        var encrypted = _sut.Protect(5, "resume.pdf", pdf);

        // Assert
        Assert.NotEqual(pdf, encrypted);
        Assert.Equal(pdf, _sut.Unprotect(5, "resume.pdf", encrypted));
    }

    [Fact]
    public void Unprotect_ShouldFail_ForAnotherUser()
    {
        // Arrange
        var encrypted = _sut.Protect(5, "resume.markdown", "secret");

        // Act + Assert
        Assert.ThrowsAny<CryptographicException>(() => _sut.Unprotect(6, "resume.markdown", encrypted));
    }

    [Fact]
    public void Unprotect_ShouldFail_ForAnotherField()
    {
        // Arrange
        var encrypted = _sut.Protect(5, "resume.markdown", "secret");

        // Act + Assert
        Assert.ThrowsAny<CryptographicException>(() => _sut.Unprotect(5, "resume.file-name", encrypted));
    }

    [Fact]
    public void Protect_ShouldRequireAUser()
    {
        Assert.Throws<UnauthorizedException>(() => _sut.Protect(0, "resume.markdown", "secret"));
    }

    [Fact]
    public void UnprotectWithMigration_ShouldRoundTrip_WithoutMigration_OnTheCurrentKey()
    {
        // Arrange
        var encrypted = _sut.Protect(5, "linkedin-session.password", "s3cret");

        // Act
        var plain = _sut.Unprotect(5, "linkedin-session.password", encrypted, out var requiresMigration);

        // Assert
        Assert.Equal("s3cret", plain);
        Assert.False(requiresMigration);
    }

    [Fact]
    public void UnprotectWithMigration_ShouldAskForMigration_AfterTheKeyRotates()
    {
        // Arrange (real key ring in a temp folder, so a new default key can be created)
        var folder = Directory.CreateTempSubdirectory("dp-keys-");
        try
        {
            var services = new ServiceCollection();
            services.AddDataProtection().PersistKeysToFileSystem(folder).SetApplicationName(UserDataProtector.ROOT_PURPOSE);
            using var provider = services.BuildServiceProvider();
            var sut = new UserDataProtector(provider.GetRequiredService<IDataProtectionProvider>());
            var encrypted = sut.Protect(5, "linkedin-session.storage-state", "{\"cookies\":[]}");

            // Act: rotation (a newer key becomes the default one; the old key keeps decrypting)
            var keyManager = provider.GetRequiredService<IKeyManager>();
            var first = Assert.Single(keyManager.GetAllKeys());
            keyManager.CreateNewKey(first.ActivationDate.AddMilliseconds(1), DateTimeOffset.UtcNow.AddDays(90));
            var plain = sut.Unprotect(5, "linkedin-session.storage-state", encrypted, out var requiresMigration);
            var reEncrypted = sut.Protect(5, "linkedin-session.storage-state", plain);
            sut.Unprotect(5, "linkedin-session.storage-state", reEncrypted, out var stillRequiresMigration);

            // Assert
            Assert.Equal("{\"cookies\":[]}", plain);
            Assert.True(requiresMigration);
            Assert.False(stillRequiresMigration);
        }
        finally
        {
            folder.Delete(recursive: true);
        }
    }

    [Fact]
    public void UnprotectWithMigration_ShouldThrowCryptographicException_ForInvalidPayloads()
    {
        Assert.ThrowsAny<CryptographicException>(() => _sut.Unprotect(5, "linkedin-session.email", "not base64 !", out _));
        var encrypted = _sut.Protect(5, "linkedin-session.email", "maria@example.com");
        Assert.ThrowsAny<CryptographicException>(() => _sut.Unprotect(6, "linkedin-session.email", encrypted, out _));
    }
}
