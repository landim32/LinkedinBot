using LinkedinBot.Domain.Saas.Models;
using LinkedinBot.Domain.Saas.Repositories.Interfaces;
using LinkedinBot.Domain.Saas.Services;
using LinkedinBot.DTO.Auth;
using LinkedinBot.DTO.Exceptions;
using LinkedinBot.DTO.Models;
using LinkedinBot.Infra.Interfaces.AppServices;
using Microsoft.Extensions.Logging.Abstractions;
using Moq;

namespace LinkedinBot.Tests.Domain.Services;

public class AuthServiceTest
{
    private static readonly DateTime EXPIRES_AT = new(2027, 3, 10, 12, 0, 0, DateTimeKind.Utc);

    private readonly Mock<IUserRepository> _users = new();
    private readonly Mock<IPasswordHashAppService> _passwordHash = new();
    private readonly Mock<IJwtTokenAppService> _jwtToken = new();
    private readonly AuthService _sut;

    public AuthServiceTest()
    {
        _passwordHash.Setup(p => p.Hash(It.IsAny<string>())).Returns<string>(p => "hash:" + p);
        _passwordHash.Setup(p => p.Verify(It.IsAny<string>(), It.IsAny<string>()))
            .Returns<string, string>((hash, password) => (hash == "hash:" + password, false));
        _jwtToken.Setup(j => j.Generate(It.IsAny<long>(), It.IsAny<string>(), It.IsAny<string>(), It.IsAny<IEnumerable<string>>()))
            .Returns(("jwt-token", EXPIRES_AT));

        _sut = new AuthService(_users.Object, _passwordHash.Object, _jwtToken.Object, NullLogger<AuthService>.Instance);
    }

    private static User ExistingUser(bool isActive = true) => new()
    {
        UserId = 5,
        Name = "Ana",
        Email = "ana@example.com",
        PasswordHash = "hash:right-password",
        IsActive = isActive
    };

    [Fact]
    public async Task RegisterAsync_ShouldCreateUserWithHashedPasswordAndReturnToken()
    {
        // Arrange
        User? inserted = null;
        _users.Setup(u => u.InsertAsync(It.IsAny<User>()))
            .Callback<User>(user => { user.UserId = 10; inserted = user; })
            .Returns(Task.CompletedTask);

        // Act
        var result = await _sut.RegisterAsync(new RegisterInfo { Name = " Ana ", Email = " Ana@Example.COM ", Password = "12345678" });

        // Assert
        Assert.NotNull(inserted);
        Assert.Equal("Ana", inserted!.Name);
        Assert.Equal("ana@example.com", inserted.Email);
        Assert.Equal("hash:12345678", inserted.PasswordHash);
        Assert.True(inserted.IsActive);
        Assert.Equal("jwt-token", result.Token);
        Assert.Equal(EXPIRES_AT, result.ExpiresAt);
        Assert.Equal(10, result.User.UserId);
        Assert.Equal("ana@example.com", result.User.Email);
        _jwtToken.Verify(j => j.Generate(10, "ana@example.com", "Ana",
            It.Is<IEnumerable<string>>(r => r.SequenceEqual(new[] { UserRoles.USER }))), Times.Once);
    }

    [Fact]
    public async Task RegisterAsync_ShouldThrowConflict_WhenEmailIsInUse()
    {
        // Arrange
        _users.Setup(u => u.ExistsEmailAsync("ana@example.com")).ReturnsAsync(true);

        // Act / Assert
        var ex = await Assert.ThrowsAsync<ConflictException>(() =>
            _sut.RegisterAsync(new RegisterInfo { Name = "Ana", Email = "ANA@example.com", Password = "12345678" }));
        Assert.Equal(AuthService.EMAIL_IN_USE, ex.Message);
        _users.Verify(u => u.InsertAsync(It.IsAny<User>()), Times.Never);
    }

    [Theory]
    [InlineData("", "ana@example.com", "12345678", "name")]
    [InlineData("Ana", "not-an-email", "12345678", "email")]
    [InlineData("Ana", "ana@example.com", "1234567", "password")]
    public async Task RegisterAsync_ShouldThrowValidation_WhenInputIsInvalid(string name, string email, string password, string field)
    {
        // Act / Assert
        var ex = await Assert.ThrowsAsync<ValidationException>(() =>
            _sut.RegisterAsync(new RegisterInfo { Name = name, Email = email, Password = password }));
        Assert.True(ex.Errors.ContainsKey(field));
        _users.Verify(u => u.InsertAsync(It.IsAny<User>()), Times.Never);
    }

    [Fact]
    public async Task LoginAsync_ShouldReturnToken_WhenCredentialsAreValid()
    {
        // Arrange
        _users.Setup(u => u.GetByEmailAsync("ana@example.com")).ReturnsAsync(ExistingUser());

        // Act
        var result = await _sut.LoginAsync(new LoginInfo { Email = " ANA@example.com", Password = "right-password" });

        // Assert
        Assert.Equal("jwt-token", result.Token);
        Assert.Equal(5, result.User.UserId);
    }

    [Fact]
    public async Task LoginAsync_ShouldGiveTheSameError_ForUnknownEmailAndWrongPassword()
    {
        // Arrange
        _users.Setup(u => u.GetByEmailAsync("ana@example.com")).ReturnsAsync(ExistingUser());

        // Act
        var unknown = await Assert.ThrowsAsync<UnauthorizedException>(() =>
            _sut.LoginAsync(new LoginInfo { Email = "nobody@example.com", Password = "right-password" }));
        var wrong = await Assert.ThrowsAsync<UnauthorizedException>(() =>
            _sut.LoginAsync(new LoginInfo { Email = "ana@example.com", Password = "wrong-password" }));

        // Assert
        Assert.Equal(AuthService.INVALID_CREDENTIALS, unknown.Message);
        Assert.Equal(unknown.Message, wrong.Message);
    }

    [Fact]
    public async Task LoginAsync_ShouldStillCheckAPassword_WhenEmailDoesNotExist()
    {
        // Act
        await Assert.ThrowsAsync<UnauthorizedException>(() =>
            _sut.LoginAsync(new LoginInfo { Email = "nobody@example.com", Password = "whatever" }));

        // Assert: same work as a wrong password, so response time does not reveal the e-mail.
        _passwordHash.Verify(p => p.Verify(It.IsAny<string>(), "whatever"), Times.Once);
    }

    [Fact]
    public async Task LoginAsync_ShouldReject_WhenUserIsInactive()
    {
        // Arrange
        _users.Setup(u => u.GetByEmailAsync("ana@example.com")).ReturnsAsync(ExistingUser(isActive: false));

        // Act / Assert
        var ex = await Assert.ThrowsAsync<UnauthorizedException>(() =>
            _sut.LoginAsync(new LoginInfo { Email = "ana@example.com", Password = "right-password" }));
        Assert.Equal(AuthService.INVALID_CREDENTIALS, ex.Message);
    }

    [Fact]
    public async Task LoginAsync_ShouldRehash_WhenHashIsOutdated()
    {
        // Arrange
        var user = ExistingUser();
        _users.Setup(u => u.GetByEmailAsync("ana@example.com")).ReturnsAsync(user);
        _passwordHash.Setup(p => p.Verify("hash:right-password", "right-password")).Returns((true, true));

        // Act
        await _sut.LoginAsync(new LoginInfo { Email = "ana@example.com", Password = "right-password" });

        // Assert
        _users.Verify(u => u.UpdateAsync(user), Times.Once);
    }

    [Fact]
    public async Task GetMeAsync_ShouldReturnUserWithoutHash()
    {
        // Arrange
        _users.Setup(u => u.GetByIdAsync(5)).ReturnsAsync(ExistingUser());

        // Act
        var me = await _sut.GetMeAsync(5);

        // Assert
        Assert.Equal(5, me.UserId);
        Assert.Equal("Ana", me.Name);
        Assert.Equal("ana@example.com", me.Email);
        Assert.Null(typeof(UserInfo).GetProperty("PasswordHash"));
    }

    [Fact]
    public async Task GetMeAsync_ShouldThrowUnauthorized_WhenUserNoLongerExists()
    {
        await Assert.ThrowsAsync<UnauthorizedException>(() => _sut.GetMeAsync(99));
    }
}
