using FluentAssertions;
using Flurl.Http;
using LinkedinBot.ApiTests.Fixtures;

namespace LinkedinBot.ApiTests.Controllers;

/// <summary>/health is a mapped endpoint (MapHealthChecks), not a controller, but is tested the same way.</summary>
[Collection("ApiTests")]
public class HealthCheckTests
{
    private readonly ApiTestFixture _fixture;

    public HealthCheckTests(ApiTestFixture fixture) => _fixture = fixture;

    [Fact]
    public async Task Get_WithoutAuth_ShouldReturnOk()
    {
        var response = await _fixture.CreateAnonymousRequest("health")
            .AllowAnyHttpStatus()
            .GetAsync();

        response.StatusCode.Should().Be(200);
        (await response.GetStringAsync()).Should().Be("Healthy");
    }
}
