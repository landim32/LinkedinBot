using System.Net.Http.Headers;
using System.Text;
using FluentAssertions;
using Flurl.Http;
using LinkedinBot.ApiTests.Fixtures;
using LinkedinBot.ApiTests.Helpers;
using LinkedinBot.DTO.Auth;
using LinkedinBot.DTO.LinkedInSessions;

namespace LinkedinBot.ApiTests.Controllers;

/// <summary>api/linkedin-session. Each test uses a new account (one session per user).</summary>
[Collection("ApiTests")]
public class LinkedInSessionControllerTests
{
    private const string PATH = "api/linkedin-session";

    private readonly ApiTestFixture _fixture;

    public LinkedInSessionControllerTests(ApiTestFixture fixture) => _fixture = fixture;

    private async Task<string> NewUserTokenAsync()
    {
        var result = await _fixture.CreateAnonymousRequest("api/auth/register")
            .PostJsonAsync(TestDataHelper.NewRegisterInfo())
            .ReceiveJson<AuthResult>();
        return result.Token;
    }

    private IFlurlRequest Request(string token, string path = PATH) =>
        _fixture.CreateAnonymousRequest(path).WithOAuthBearerToken(token).AllowAnyHttpStatus();

    private static Task<IFlurlResponse> PutStorageState(IFlurlRequest request, string json)
    {
        var content = new StringContent(json, Encoding.UTF8);
        content.Headers.ContentType = new MediaTypeHeaderValue("application/json");
        return request.AppendPathSegment("storage-state").PutAsync(content);
    }

    [Fact]
    public async Task StorageState_ShouldBeSaved_KeepingOnlyLinkedInCookies_AndNeverReturned()
    {
        var token = await NewUserTokenAsync();

        var response = await PutStorageState(Request(token), TestDataHelper.NewStorageState());

        response.StatusCode.Should().Be(200);
        var body = await response.GetStringAsync();
        body.Should().NotContain(TestDataHelper.LI_AT_VALUE);
        var info = await Request(token).GetJsonAsync<LinkedInSessionInfo>();
        info.HasStorageState.Should().BeTrue();
        info.CookieCount.Should().Be(1);
        info.StorageStateExpiresAt.Should().BeAfter(DateTime.UtcNow);
        info.HasCredentials.Should().BeFalse();

        (await Request(token).DeleteAsync()).StatusCode.Should().Be(204);
        (await Request(token).GetAsync()).StatusCode.Should().Be(404);
    }

    [Theory]
    [InlineData("not json")]
    [InlineData("""{ "cookies": [] }""")]
    [InlineData("""{ "cookies": [ { "name": "li_at", "value": 1, "domain": "www.linkedin.com" } ] }""")]
    public async Task StorageState_Invalid_ShouldReturn400(string json)
    {
        var token = await NewUserTokenAsync();

        var response = await PutStorageState(Request(token), json);

        response.StatusCode.Should().Be(400);
        (await response.GetStringAsync()).Should().Contain("message");
    }

    [Fact]
    public async Task StorageState_TooLarge_ShouldReturn413()
    {
        var token = await NewUserTokenAsync();
        var json = $$"""{ "cookies": [], "padding": "{{new string('x', 300 * 1024)}}" }""";

        var response = await PutStorageState(Request(token), json);

        response.StatusCode.Should().Be(413);
    }

    [Fact]
    public async Task Credentials_ShouldBeSavedEncrypted_AndOnlyAMaskedEmailReturned()
    {
        var token = await NewUserTokenAsync();

        var response = await Request(token, $"{PATH}/credentials")
            .PutJsonAsync(new LinkedInCredentialsInfo { Email = "maria.silva@example.com", Password = "linkedin-pass" });

        response.StatusCode.Should().Be(200);
        var body = await response.GetStringAsync();
        body.Should().NotContain("linkedin-pass").And.NotContain("maria.silva");
        var info = await Request(token).GetJsonAsync<LinkedInSessionInfo>();
        info.HasCredentials.Should().BeTrue();
        info.MaskedEmail.Should().Be("ma***@example.com");

        (await Request(token, $"{PATH}/credentials").DeleteAsync()).StatusCode.Should().Be(204);
        (await Request(token, $"{PATH}/credentials").DeleteAsync()).StatusCode.Should().Be(404);
    }

    [Fact]
    public async Task Credentials_Invalid_ShouldReturnValidationProblem()
    {
        var token = await NewUserTokenAsync();

        var response = await Request(token, $"{PATH}/credentials")
            .PutJsonAsync(new LinkedInCredentialsInfo { Email = "maria", Password = "" });

        response.StatusCode.Should().Be(400);
        var body = await response.GetStringAsync();
        body.Should().Contain("email").And.Contain("password");
    }

    [Fact]
    public async Task Get_ShouldNotSeeTheSessionOfAnotherUser()
    {
        var alice = await NewUserTokenAsync();
        var bob = await NewUserTokenAsync();
        await PutStorageState(Request(alice), TestDataHelper.NewStorageState());

        (await Request(bob).GetAsync()).StatusCode.Should().Be(404);
        (await Request(bob).DeleteAsync()).StatusCode.Should().Be(404);

        await Request(alice).DeleteAsync();
    }

    [Fact]
    public async Task Get_WithoutToken_ShouldReturn401()
    {
        var response = await _fixture.CreateAnonymousRequest(PATH).AllowAnyHttpStatus().GetAsync();

        response.StatusCode.Should().Be(401);
    }
}
