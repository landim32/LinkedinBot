using Flurl;
using Flurl.Http;
using Microsoft.Extensions.Configuration;

namespace LinkedinBot.ApiTests.Fixtures;

/// <summary>
/// Shared fixture of the API tests (runs against an API already running at ApiBaseUrl).
/// The API has no authentication yet: when the dotnet-auth endpoints (api/auth/login) arrive, add the
/// login in InitializeAsync and CreateAuthenticatedRequest, following the dotnet-test-api skill.
/// </summary>
public class ApiTestFixture : IAsyncLifetime
{
    public string BaseUrl { get; private set; } = string.Empty;

    private IConfiguration _configuration = null!;

    public Task InitializeAsync()
    {
        _configuration = new ConfigurationBuilder()
            .SetBasePath(Directory.GetCurrentDirectory())
            .AddJsonFile("appsettings.Test.json", optional: false)
            .AddEnvironmentVariables()
            .Build();

        BaseUrl = RequireConfig("ApiBaseUrl");
        var timeout = int.TryParse(_configuration["Timeout"], out var seconds) ? seconds : 30;
        FlurlHttp.Clients.WithDefaults(builder => builder.WithTimeout(TimeSpan.FromSeconds(timeout)));

        return Task.CompletedTask;
    }

    public Task DisposeAsync() => Task.CompletedTask;

    public IFlurlRequest CreateAnonymousRequest(string path) =>
        new FlurlRequest(new Url(BaseUrl).AppendPathSegment(path));

    private string RequireConfig(string key)
    {
        var value = _configuration[key] ?? throw new Exception($"Missing required config key '{key}'.");
        if (value.StartsWith("REPLACE_VIA_ENV_"))
        {
            var envVar = value.Substring("REPLACE_VIA_ENV_".Length);
            throw new Exception($"Config key '{key}' still holds the placeholder. " +
                $"Export environment variable '{envVar}' before running the tests.");
        }
        return value;
    }
}
