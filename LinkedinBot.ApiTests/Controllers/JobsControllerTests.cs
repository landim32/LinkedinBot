using FluentAssertions;
using Flurl.Http;
using LinkedinBot.ApiTests.Fixtures;
using LinkedinBot.ApiTests.Helpers;
using LinkedinBot.DTO.Auth;
using LinkedinBot.DTO.Jobs;

namespace LinkedinBot.ApiTests.Controllers;

/// <summary>
/// api/jobs. Jobs are only created by the cloud bot, so a new account has none: these tests cover the contract,
/// the validation, the per-user 404 and the authentication (the status flow itself is covered by the unit tests).
/// </summary>
[Collection("ApiTests")]
public class JobsControllerTests
{
    private const string PATH = "api/jobs";

    private readonly ApiTestFixture _fixture;

    public JobsControllerTests(ApiTestFixture fixture) => _fixture = fixture;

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
    public async Task List_ShouldBeEmpty_ForANewUser_WithTheDefaultPage()
    {
        var token = await NewUserTokenAsync();

        var page = await Request(token).GetJsonAsync<PagedResultInfo<UserJobInfo>>();

        page.Items.Should().BeEmpty();
        page.Total.Should().Be(0);
        page.Page.Should().Be(1);
        page.PageSize.Should().Be(20);
    }

    [Fact]
    public async Task List_ShouldAcceptAStatusFilter()
    {
        var token = await NewUserTokenAsync();

        var response = await Request(token).SetQueryParams(new { status = "ManualPending,AutoApply", page = 2, pageSize = 50 }).GetAsync();

        response.StatusCode.Should().Be(200);
        var page = await response.GetJsonAsync<PagedResultInfo<UserJobInfo>>();
        page.Page.Should().Be(2);
        page.PageSize.Should().Be(50);
    }

    [Theory]
    [InlineData("status=Unknown")]
    [InlineData("status=1")]
    [InlineData("page=0")]
    [InlineData("page=2147483647&pageSize=100")]
    [InlineData("pageSize=101")]
    [InlineData("searchPreferenceId=0")]
    public async Task List_ShouldAnswer400_WhenTheQueryIsInvalid(string query)
    {
        var token = await NewUserTokenAsync();

        // The query must go through SetQueryParam: concatenating "?..." to the path makes Flurl encode the "?"
        // as part of the path segment, and the API answers 404 for an unknown route instead of 400.
        var request = Request(token);
        foreach (var pair in query.Split('&'))
        {
            var parts = pair.Split('=', 2);
            request.SetQueryParam(parts[0], parts[1]);
        }

        var response = await request.GetAsync();

        response.StatusCode.Should().Be(400);
    }

    [Fact]
    public async Task Get_ShouldAnswer404_ForAJobThatIsNotTheUsers()
    {
        var token = await NewUserTokenAsync();

        var response = await Request(token, $"{PATH}/1").GetAsync();

        response.StatusCode.Should().Be(404);
    }

    [Theory]
    [InlineData(PATH)]
    [InlineData(PATH + "/1")]
    public async Task Endpoints_ShouldRequireAuthentication(string path)
    {
        var response = await _fixture.CreateAnonymousRequest(path).AllowAnyHttpStatus().GetAsync();

        response.StatusCode.Should().Be(401);
    }

    /// <summary>A new account has no pending job: only the query with the pending filter can be checked here.</summary>
    [Fact]
    public async Task List_ShouldAnswerTheDocumentedShape_ForPendingJobs()
    {
        var token = await NewUserTokenAsync();

        var response = await Request(token).SetQueryParams(new { status = "ManualPending" }).GetAsync();

        response.StatusCode.Should().Be(200);
        (await response.GetJsonAsync<PagedResultInfo<UserJobDetailInfo>>()).Items.Should().BeEmpty();
    }
}
