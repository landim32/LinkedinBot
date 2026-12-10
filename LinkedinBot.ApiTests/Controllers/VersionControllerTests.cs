using FluentAssertions;
using Flurl.Http;
using LinkedinBot.ApiTests.Fixtures;

namespace LinkedinBot.ApiTests.Controllers;

[Collection("ApiTests")]
public class VersionControllerTests
{
    private readonly ApiTestFixture _fixture;

    public VersionControllerTests(ApiTestFixture fixture) => _fixture = fixture;

    [Fact]
    public async Task Get_WithoutAuth_ShouldReturnOk()
    {
        var response = await _fixture.CreateAnonymousRequest("api/version")
            .AllowAnyHttpStatus()
            .GetAsync();

        response.StatusCode.Should().Be(200);
        var body = await response.GetJsonAsync<VersionResponse>();
        body.Name.Should().Be("LinkedinBot.Api");
        body.Version.Should().NotBeNullOrWhiteSpace();
    }

    private class VersionResponse
    {
        public string Name { get; set; } = string.Empty;
        public string? Version { get; set; }
    }
}
