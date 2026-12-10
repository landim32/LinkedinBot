using LinkedinBot.DTO.Auth;

namespace LinkedinBot.Domain.Saas.Services.Interfaces;

/// <summary>
/// Accounts of the SaaS (skill dotnet-auth): register, login and the current user. Errors are thrown as
/// <see cref="LinkedinBot.DTO.Exceptions.AppException"/>.
/// </summary>
public interface IAuthService
{
    /// <summary>Creates the account and logs it in. Duplicate e-mail: ConflictException (409).</summary>
    Task<AuthResult> RegisterAsync(RegisterInfo info);

    /// <summary>Invalid e-mail or password always give the same UnauthorizedException (401).</summary>
    Task<AuthResult> LoginAsync(LoginInfo info);

    Task<UserInfo> GetMeAsync(long userId);
}
