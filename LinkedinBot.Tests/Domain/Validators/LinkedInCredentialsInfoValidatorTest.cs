using LinkedinBot.Domain.Saas.Validators;
using LinkedinBot.DTO.LinkedInSessions;

namespace LinkedinBot.Tests.Domain.Validators;

public class LinkedInCredentialsInfoValidatorTest
{
    private readonly LinkedInCredentialsInfoValidator _sut = new();

    [Theory]
    [InlineData("maria@example.com")]
    [InlineData("  maria@example.com  ")]
    public void Validate_ShouldAcceptValidCredentials(string email)
    {
        // Act
        var result = _sut.Validate(new LinkedInCredentialsInfo { Email = email, Password = "s3cret" });

        // Assert
        Assert.True(result.IsValid);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("   ")]
    [InlineData("maria")]
    [InlineData("@example.com")]
    [InlineData("maria@")]
    [InlineData("ma ria@example.com")]
    [InlineData("a@b@example.com")]
    public void Validate_ShouldRejectInvalidEmails(string? email)
    {
        // Act
        var result = _sut.Validate(new LinkedInCredentialsInfo { Email = email!, Password = "s3cret" });

        // Assert
        Assert.Single(result.Errors);
        Assert.Equal(nameof(LinkedInCredentialsInfo.Email), result.Errors[0].PropertyName);
    }

    [Fact]
    public void Validate_ShouldRejectTooLongEmails()
    {
        // Act
        var result = _sut.Validate(new LinkedInCredentialsInfo { Email = new string('a', 250) + "@x.com", Password = "s3cret" });

        // Assert
        Assert.Contains("at most", Assert.Single(result.Errors).ErrorMessage);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    public void Validate_ShouldRequireThePassword(string? password)
    {
        // Act
        var result = _sut.Validate(new LinkedInCredentialsInfo { Email = "maria@example.com", Password = password! });

        // Assert
        Assert.Equal(nameof(LinkedInCredentialsInfo.Password), Assert.Single(result.Errors).PropertyName);
    }

    [Fact]
    public void Validate_ShouldRejectTooLongPasswords()
    {
        // Act
        var result = _sut.Validate(new LinkedInCredentialsInfo { Email = "maria@example.com", Password = new string('x', 201) });

        // Assert
        Assert.Equal(nameof(LinkedInCredentialsInfo.Password), Assert.Single(result.Errors).PropertyName);
    }

    [Fact]
    public void ToString_ShouldNotPrintTheEmailNorThePassword()
    {
        // Arrange
        var info = new LinkedInCredentialsInfo { Email = "maria@example.com", Password = "s3cret" };
        var credentials = new LinkedInCredentials("maria@example.com", "s3cret");

        // Assert
        Assert.DoesNotContain("maria", info.ToString());
        Assert.DoesNotContain("s3cret", info.ToString());
        Assert.DoesNotContain("maria", credentials.ToString());
        Assert.DoesNotContain("s3cret", credentials.ToString());
    }
}
