namespace LinkedinBot.Infra.Interfaces.AppServices;

/// <summary>SaaS: signs access tokens (JWT, HS256). Refresh tokens are handled by the auth service.</summary>
public interface IJwtTokenAppService
{
    /// <summary>Access token with the claims sub, email, name, jti and scope.</summary>
    (string Token, DateTime ExpiresAt) Generate(Guid userId, string email, string name, string scope);
}
