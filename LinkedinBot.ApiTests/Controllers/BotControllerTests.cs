using FluentAssertions;
using Flurl.Http;
using LinkedinBot.ApiTests.Fixtures;
using LinkedinBot.ApiTests.Helpers;
using LinkedinBot.DTO.Auth;
using LinkedinBot.DTO.Bot;
using LinkedinBot.DTO.SearchPreferences;

namespace LinkedinBot.ApiTests.Controllers;

/// <summary>api/bot. Each test uses a new account, so the pause switch and the searches start from zero.</summary>
[Collection("ApiTests")]
public class BotControllerTests
{
    private const string PATH = "api/bot";

    private readonly ApiTestFixture _fixture;

    public BotControllerTests(ApiTestFixture fixture) => _fixture = fixture;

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
    public async Task GetStatus_ShouldStartRunning_WithNoSearchesNorRuns()
    {
        var token = await NewUserTokenAsync();

        var status = await Request(token).GetJsonAsync<BotStatusInfo>();

        status.Paused.Should().BeFalse();
        status.PausedAt.Should().BeNull();
        status.AccessLost.Should().BeNull();
        status.Searches.Should().BeEmpty();
        status.RecentRuns.Should().BeEmpty();
    }

    [Fact]
    public async Task PauseAndResume_ShouldToggleTheSwitch_AndBeIdempotent()
    {
        var token = await NewUserTokenAsync();

        var paused = await Request(token, $"{PATH}/pause").PostAsync().ReceiveJson<BotStatusInfo>();
        paused.Paused.Should().BeTrue();
        paused.PausedAt.Should().NotBeNull();
        paused.AccessLost.Should().BeNull();

        var pausedAgain = await Request(token, $"{PATH}/pause").PostAsync().ReceiveJson<BotStatusInfo>();
        pausedAgain.PausedAt.Should().Be(paused.PausedAt);

        var resumed = await Request(token, $"{PATH}/resume").PostAsync().ReceiveJson<BotStatusInfo>();
        resumed.Paused.Should().BeFalse();
        resumed.PausedAt.Should().BeNull();
        resumed.AccessLost.Should().BeNull();

        (await Request(token).GetJsonAsync<BotStatusInfo>()).Paused.Should().BeFalse();
    }

    [Fact]
    public async Task GetStatus_ShouldListOnlyTheUsersOwnSearches()
    {
        var token = await NewUserTokenAsync();
        var otherToken = await NewUserTokenAsync();
        var search = await Request(token, "api/search-preferences")
            .PostJsonAsync(TestDataHelper.NewSearchPreference("mine"))
            .ReceiveJson<SearchPreferenceInfo>();

        var mine = await Request(token).GetJsonAsync<BotStatusInfo>();
        var other = await Request(otherToken).GetJsonAsync<BotStatusInfo>();

        var schedule = mine.Searches.Should().ContainSingle().Subject;
        schedule.SearchPreferenceId.Should().Be(search.SearchPreferenceId);
        schedule.Name.Should().Be("mine");
        schedule.Enabled.Should().BeTrue();
        schedule.SearchIntervalMinutes.Should().Be(search.SearchIntervalMinutes);
        other.Searches.Should().BeEmpty();
    }

    [Fact]
    public async Task PausingOneUser_ShouldNotPauseAnother()
    {
        var token = await NewUserTokenAsync();
        var otherToken = await NewUserTokenAsync();

        await Request(token, $"{PATH}/pause").PostAsync();

        (await Request(otherToken).GetJsonAsync<BotStatusInfo>()).Paused.Should().BeFalse();
    }

    [Theory]
    [InlineData("GET", PATH)]
    [InlineData("POST", PATH + "/pause")]
    [InlineData("POST", PATH + "/resume")]
    public async Task Endpoints_ShouldRequireAuthentication(string method, string path)
    {
        var request = _fixture.CreateAnonymousRequest(path).AllowAnyHttpStatus();

        var response = method == "GET" ? await request.GetAsync() : await request.PostAsync();

        response.StatusCode.Should().Be(401);
    }
}
