using System.Security.Claims;
using LinkedinBot.Api.Extensions;
using LinkedinBot.DTO.Exceptions;

namespace LinkedinBot.Tests.API.Extensions;

public class ClaimsPrincipalExtensionsTest
{
    private static ClaimsPrincipal Principal(params Claim[] claims) => new(new ClaimsIdentity(claims, "Bearer"));

    [Fact]
    public void GetUserId_ShouldReadTheSubClaim()
    {
        Assert.Equal(42, Principal(new Claim("sub", "42")).GetUserId());
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("abc")]
    [InlineData("0")]
    [InlineData("-1")]
    public void GetUserId_ShouldThrowUnauthorized_WhenSubIsMissingOrInvalid(string? sub)
    {
        var principal = sub is null ? Principal() : Principal(new Claim("sub", sub));

        Assert.Throws<UnauthorizedException>(() => principal.GetUserId());
    }
}
