using LinkedinBot.Infra.Saas.AppServices;

namespace LinkedinBot.Tests.Infra.AppServices;

public class CurrentUserContextTest
{
    [Fact]
    public void UserId_ShouldBeZero_WhenNotSet()
    {
        // Arrange
        var sut = new CurrentUserContext();

        // Assert
        Assert.Equal(0, sut.UserId);
    }

    [Fact]
    public void SetUser_ShouldAllowSettingTheSameUserAgain()
    {
        // Arrange
        var sut = new CurrentUserContext();

        // Act
        sut.SetUser(7);
        sut.SetUser(7);

        // Assert
        Assert.Equal(7, sut.UserId);
    }

    [Fact]
    public void SetUser_ShouldThrow_WhenAnotherUserIsAlreadySet()
    {
        // Arrange
        var sut = new CurrentUserContext();
        sut.SetUser(7);

        // Act
        var exception = Record.Exception(() => sut.SetUser(8));

        // Assert
        Assert.IsType<InvalidOperationException>(exception);
        Assert.Equal(7, sut.UserId);
    }

    [Theory]
    [InlineData(0)]
    [InlineData(-1)]
    public void SetUser_ShouldThrow_WhenIdIsNotPositive(long userId)
    {
        // Arrange
        var sut = new CurrentUserContext();

        // Act
        var exception = Record.Exception(() => sut.SetUser(userId));

        // Assert
        Assert.IsType<ArgumentOutOfRangeException>(exception);
    }
}
