using System.Security.Cryptography;
using LinkedinBot.DTO.Exceptions;
using LinkedinBot.Infra.Saas.AppServices;
using Microsoft.AspNetCore.DataProtection;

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
}
