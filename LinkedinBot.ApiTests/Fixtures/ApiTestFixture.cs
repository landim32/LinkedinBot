using Flurl;
using Flurl.Http;
using LinkedinBot.DTO.Auth;
using Microsoft.Extensions.Configuration;

namespace LinkedinBot.ApiTests.Fixtures;

/// <summary>
/// Shared fixture of the API tests (runs against an API already running at ApiBaseUrl), skill dotnet-test-api.
/// Logs in with Auth:Email / Auth:Password (env Auth__Email / Auth__Password). The API has self-registration,
/// so if that account does not exist yet the fixture registers it first.
/// </summary>
public class ApiTestFixture : IAsyncLifetime
{
    public string BaseUrl { get; private set; } = string.Empty;
    public string AuthToken { get; private set; } = string.Empty;
    public string Email { get; private set; } = string.Empty;

    private IConfiguration _configuration = null!;

    public async Task InitializeAsync()
    {
        _configuration = new ConfigurationBuilder()
            .SetBasePath(Directory.GetCurrentDirectory())
            .AddJsonFile("appsettings.Test.json", optional: false)
            .AddEnvironmentVariables()
            .Build();

        BaseUrl = RequireConfig("ApiBaseUrl");
        var timeout = int.TryParse(_configuration["Timeout"], out var seconds) ? seconds : 30;
        FlurlHttp.Clients.WithDefaults(builder => builder.WithTimeout(TimeSpan.FromSeconds(timeout)));

        Email = RequireConfig("Auth:Email");
        var password = RequireConfig("Auth:Password");

        try
        {
            var login = await CreateAnonymousRequest("api/auth/login")
                .AllowHttpStatus(401)
                .PostJsonAsync(new LoginInfo { Email = Email, Password = password });

            if (login.StatusCode == 401)
            {
                login = await CreateAnonymousRequest("api/auth/register")
                    .PostJsonAsync(new RegisterInfo { Name = "API Tests", Email = Email, Password = password });
            }

            AuthToken = (await login.GetJsonAsync<AuthResult>()).Token;
            if (string.IsNullOrWhiteSpace(AuthToken))
                throw new Exception("Login at api/auth/login returned no token.");
        }
        catch (FlurlHttpException ex)
        {
            throw new Exception($"Failed to authenticate for API tests. Status: {ex.StatusCode}. " +
                $"Ensure the API is running at {BaseUrl} and the credentials are correct.", ex);
        }
    }

    public Task DisposeAsync() => Task.CompletedTask;

    public IFlurlRequest CreateAuthenticatedRequest(string path) =>
        new Url(BaseUrl).AppendPathSegment(path).WithOAuthBearerToken(AuthToken);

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
