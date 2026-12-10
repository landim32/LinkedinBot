namespace LinkedinBot.Infra.Interfaces.AppServices;

/// <summary>SaaS: signs the API access token (JWT HS256, skill dotnet-auth).</summary>
public interface IJwtTokenAppService
{
    /// <summary>Token with the claims sub, email, name, jti and role; ExpiresAt (UTC) equals its "exp".</summary>
    (string Token, DateTime ExpiresAt) Generate(long userId, string email, string name, IEnumerable<string> roles);
}
