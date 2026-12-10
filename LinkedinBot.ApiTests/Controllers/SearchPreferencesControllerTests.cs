using FluentAssertions;
using Flurl.Http;
using LinkedinBot.ApiTests.Fixtures;
using LinkedinBot.ApiTests.Helpers;
using LinkedinBot.DTO.Auth;
using LinkedinBot.DTO.SearchPreferences;

namespace LinkedinBot.ApiTests.Controllers;

[Collection("ApiTests")]
public class SearchPreferencesControllerTests
{
    private const string PATH = "api/search-preferences";
    private const int MAX_PER_USER = 10;

    private readonly ApiTestFixture _fixture;

    public SearchPreferencesControllerTests(ApiTestFixture fixture) => _fixture = fixture;

    /// <summary>A new account, so tests that depend on the count (limit, list) start from zero.</summary>
    private async Task<string> NewUserTokenAsync()
    {
        var result = await _fixture.CreateAnonymousRequest("api/auth/register")
            .PostJsonAsync(TestDataHelper.NewRegisterInfo())
            .ReceiveJson<AuthResult>();
        return result.Token;
    }

    private IFlurlRequest Request(string token, string path = PATH) =>
        _fixture.CreateAnonymousRequest(path).WithOAuthBearerToken(token).AllowAnyHttpStatus();

    [Fact]
    public async Task Create_WithRequiredFieldsOnly_ShouldReturnCreatedWithDefaults()
    {
        var info = TestDataHelper.NewSearchPreference();

        var response = await _fixture.CreateAuthenticatedRequest(PATH)
            .AllowAnyHttpStatus()
            .PostJsonAsync(info);

        response.StatusCode.Should().Be(201);
        response.Headers.FirstOrDefault("Location").Should().NotBeNullOrEmpty();
        var body = await response.GetJsonAsync<SearchPreferenceInfo>();
        body.SearchPreferenceId.Should().BePositive();
        body.Name.Should().Be(info.Name);
        body.GeoId.Should().Be("106057199");
        body.Distance.Should().Be(25);
        body.ExperienceLevel.Should().Be("4");
        body.RemoteFilter.Should().Be("2");
        body.SearchIntervalMinutes.Should().Be(5);
        body.CompatibilityThreshold.Should().Be(0.6);
        body.Enabled.Should().BeTrue();

        await _fixture.CreateAuthenticatedRequest($"{PATH}/{body.SearchPreferenceId}").DeleteAsync();
    }

    [Fact]
    public async Task Crud_ShouldCreateGetListUpdateAndDelete()
    {
        var token = await NewUserTokenAsync();

        var created = await Request(token).PostJsonAsync(TestDataHelper.NewSearchPreference("first"))
            .ReceiveJson<SearchPreferenceInfo>();

        var got = await Request(token, $"{PATH}/{created.SearchPreferenceId}").GetJsonAsync<SearchPreferenceInfo>();
        got.Name.Should().Be("first");

        var update = TestDataHelper.NewSearchPreference("renamed");
        update.RemoteFilter = "3,1";
        update.CompatibilityThreshold = 0.75;
        update.Enabled = false;
        var updateResponse = await Request(token, $"{PATH}/{created.SearchPreferenceId}").PutJsonAsync(update);
        updateResponse.StatusCode.Should().Be(200);
        var updated = await updateResponse.GetJsonAsync<SearchPreferenceInfo>();
        updated.Name.Should().Be("renamed");
        updated.RemoteFilter.Should().Be("1,3");
        updated.CompatibilityThreshold.Should().Be(0.75);
        updated.Enabled.Should().BeFalse();

        var list = await Request(token).GetJsonAsync<List<SearchPreferenceInfo>>();
        list.Should().ContainSingle().Which.Name.Should().Be("renamed");

        var deleteResponse = await Request(token, $"{PATH}/{created.SearchPreferenceId}").DeleteAsync();
        deleteResponse.StatusCode.Should().Be(204);
        var afterDelete = await Request(token, $"{PATH}/{created.SearchPreferenceId}").GetAsync();
        afterDelete.StatusCode.Should().Be(404);
    }

    [Fact]
    public async Task AnotherUsersSearch_ShouldReturnNotFound()
    {
        var owner = await NewUserTokenAsync();
        var other = await NewUserTokenAsync();
        var created = await Request(owner).PostJsonAsync(TestDataHelper.NewSearchPreference())
            .ReceiveJson<SearchPreferenceInfo>();
        var path = $"{PATH}/{created.SearchPreferenceId}";

        (await Request(other, path).GetAsync()).StatusCode.Should().Be(404);
        (await Request(other, path).PutJsonAsync(TestDataHelper.NewSearchPreference())).StatusCode.Should().Be(404);
        (await Request(other, path).DeleteAsync()).StatusCode.Should().Be(404);
        (await Request(other).GetJsonAsync<List<SearchPreferenceInfo>>()).Should().BeEmpty();
        (await Request(owner, path).GetAsync()).StatusCode.Should().Be(200);
    }

    [Fact]
    public async Task Create_BeyondTheLimit_ShouldReturnConflict()
    {
        var token = await NewUserTokenAsync();
        for (var i = 0; i < MAX_PER_USER; i++)
            (await Request(token).PostJsonAsync(TestDataHelper.NewSearchPreference($"s{i}"))).StatusCode.Should().Be(201);

        var response = await Request(token).PostJsonAsync(TestDataHelper.NewSearchPreference("one too many"));

        response.StatusCode.Should().Be(409);
        (await Request(token).GetJsonAsync<List<SearchPreferenceInfo>>()).Should().HaveCount(MAX_PER_USER);
    }

    [Fact]
    public async Task Create_WithInvalidFields_ShouldReturnValidationProblem()
    {
        var info = TestDataHelper.NewSearchPreference();
        info.Distance = 7;
        info.CompatibilityThreshold = 1.5;

        var response = await _fixture.CreateAuthenticatedRequest(PATH)
            .AllowAnyHttpStatus()
            .PostJsonAsync(info);

        response.StatusCode.Should().Be(400);
        var body = await response.GetStringAsync();
        body.Should().Contain("distance").And.Contain("compatibilityThreshold");
    }

    [Fact]
    public async Task List_WithoutToken_ShouldReturnUnauthorized()
    {
        var response = await _fixture.CreateAnonymousRequest(PATH)
            .AllowAnyHttpStatus()
            .GetAsync();

        response.StatusCode.Should().Be(401);
    }
}
