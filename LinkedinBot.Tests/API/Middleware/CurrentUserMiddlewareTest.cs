using System.Security.Claims;
using LinkedinBot.Api.Middleware;
using LinkedinBot.Infra.Saas.AppServices;
using Microsoft.AspNetCore.Http;

namespace LinkedinBot.Tests.API.Middleware;

public class CurrentUserMiddlewareTest
{
    private static async Task<long> RunAsync(ClaimsPrincipal user)
    {
        var currentUser = new CurrentUserContext();
        var nextCalled = false;
        var sut = new CurrentUserMiddleware(_ => { nextCalled = true; return Task.CompletedTask; });
        var context = new DefaultHttpContext { User = user };

        await sut.InvokeAsync(context, currentUser);

        Assert.True(nextCalled);
        return currentUser.UserId;
    }

    private static ClaimsPrincipal Authenticated(params Claim[] claims) =>
        new(new ClaimsIdentity(claims, authenticationType: "Bearer"));

    [Fact]
    public async Task InvokeAsync_ShouldSetUserFromSubClaim_WhenAuthenticated()
    {
        // Act
        var userId = await RunAsync(Authenticated(new Claim(CurrentUserMiddleware.USER_ID_CLAIM, "42")));

        // Assert
        Assert.Equal(42, userId);
    }

    [Fact]
    public async Task InvokeAsync_ShouldLeaveUserUnset_WhenAnonymous()
    {
        // Arrange: a "sub" claim on an unauthenticated identity must be ignored.
        var anonymous = new ClaimsPrincipal(new ClaimsIdentity(new[] { new Claim(CurrentUserMiddleware.USER_ID_CLAIM, "42") }));

        // Act
        var userId = await RunAsync(anonymous);

        // Assert
        Assert.Equal(0, userId);
    }

    [Theory]
    [InlineData("abc")]
    [InlineData("-3")]
    [InlineData("0")]
    public async Task InvokeAsync_ShouldLeaveUserUnset_WhenSubIsNotAPositiveId(string sub)
    {
        // Act
        var userId = await RunAsync(Authenticated(new Claim(CurrentUserMiddleware.USER_ID_CLAIM, sub)));

        // Assert
        Assert.Equal(0, userId);
    }
}
