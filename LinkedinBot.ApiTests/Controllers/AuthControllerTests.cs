using FluentAssertions;
using Flurl.Http;
using LinkedinBot.ApiTests.Fixtures;
using LinkedinBot.ApiTests.Helpers;
using LinkedinBot.DTO.Auth;

namespace LinkedinBot.ApiTests.Controllers;

[Collection("ApiTests")]
public class AuthControllerTests
{
    private readonly ApiTestFixture _fixture;

    public AuthControllerTests(ApiTestFixture fixture) => _fixture = fixture;

    [Fact]
    public async Task Register_WithNewEmail_ShouldReturnCreatedWithToken()
    {
        var info = TestDataHelper.NewRegisterInfo();

        var response = await _fixture.CreateAnonymousRequest("api/auth/register")
            .AllowAnyHttpStatus()
            .PostJsonAsync(info);

        response.StatusCode.Should().Be(201);
        var body = await response.GetJsonAsync<AuthResult>();
        body.Token.Should().NotBeNullOrWhiteSpace();
        body.ExpiresAt.Should().BeAfter(DateTime.UtcNow.AddDays(1));
        body.User.Email.Should().Be(info.Email);
        body.User.UserId.Should().BePositive();
    }

    [Fact]
    public async Task Register_WithExistingEmail_ShouldReturnConflict()
    {
        var info = TestDataHelper.NewRegisterInfo();
        await _fixture.CreateAnonymousRequest("api/auth/register").PostJsonAsync(info);

        var response = await _fixture.CreateAnonymousRequest("api/auth/register")
            .AllowAnyHttpStatus()
            .PostJsonAsync(info);

        response.StatusCode.Should().Be(409);
    }

    [Fact]
    public async Task Register_WithShortPassword_ShouldReturnBadRequest()
    {
        var info = TestDataHelper.NewRegisterInfo();
        info.Password = "short";

        var response = await _fixture.CreateAnonymousRequest("api/auth/register")
            .AllowAnyHttpStatus()
            .PostJsonAsync(info);

        response.StatusCode.Should().Be(400);
    }

    [Fact]
    public async Task Login_WithWrongPasswordOrUnknownEmail_ShouldReturnSameUnauthorized()
    {
        var wrongPassword = await _fixture.CreateAnonymousRequest("api/auth/login")
            .AllowAnyHttpStatus()
            .PostJsonAsync(new LoginInfo { Email = _fixture.Email, Password = "wrong-password" });
        var unknownEmail = await _fixture.CreateAnonymousRequest("api/auth/login")
            .AllowAnyHttpStatus()
            .PostJsonAsync(new LoginInfo { Email = $"nobody-{Guid.NewGuid():N}@example.com", Password = "wrong-password" });

        wrongPassword.StatusCode.Should().Be(401);
        unknownEmail.StatusCode.Should().Be(401);
        (await wrongPassword.GetStringAsync()).Should().Be(await unknownEmail.GetStringAsync());
    }

    [Fact]
    public async Task Login_FromBrowserExtension_ShouldReturnOkWithoutCorsHeader()
    {
        // The extension calls the API through its host permission: CORS stays closed to websites.
        var info = TestDataHelper.NewRegisterInfo();
        await _fixture.CreateAnonymousRequest("api/auth/register").PostJsonAsync(info);

        var response = await _fixture.CreateAnonymousRequest("api/auth/login")
            .WithHeader("Origin", "chrome-extension://abcdefghijklmnopabcdefghijklmnop")
            .AllowAnyHttpStatus()
            .PostJsonAsync(new LoginInfo { Email = info.Email, Password = info.Password });

        response.StatusCode.Should().Be(200);
        response.Headers.Contains("Access-Control-Allow-Origin").Should().BeFalse();
    }

    [Fact]
    public async Task Me_WithToken_ShouldReturnLoggedUser()
    {
        var response = await _fixture.CreateAuthenticatedRequest("api/auth/me")
            .AllowAnyHttpStatus()
            .GetAsync();

        response.StatusCode.Should().Be(200);
        var body = await response.GetJsonAsync<UserInfo>();
        body.Email.Should().Be(_fixture.Email.Trim().ToLowerInvariant());
    }

    [Fact]
    public async Task Me_WithoutToken_ShouldReturnUnauthorized()
    {
        var response = await _fixture.CreateAnonymousRequest("api/auth/me")
            .AllowAnyHttpStatus()
            .GetAsync();

        response.StatusCode.Should().Be(401);
    }

    [Fact]
    public async Task Me_WithTamperedToken_ShouldReturnUnauthorized()
    {
        // Same header and payload, different signature.
        var parts = _fixture.AuthToken.Split('.');
        var tampered = $"{parts[0]}.{parts[1]}.{new string('A', parts[2].Length)}";

        var response = await _fixture.CreateAnonymousRequest("api/auth/me")
            .WithOAuthBearerToken(tampered)
            .AllowAnyHttpStatus()
            .GetAsync();

        response.StatusCode.Should().Be(401);
    }
}
