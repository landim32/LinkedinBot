using LinkedinBot.DTO.Auth;

namespace LinkedinBot.Domain.Saas.Services.Interfaces;

/// <summary>
/// Account flows. Register, resend confirmation and forgot password never reveal whether an e-mail is
/// registered. Errors are thrown as <see cref="LinkedinBot.DTO.Exceptions.AppException"/>.
/// </summary>
public interface IAuthService
{
    Task<MessageResult> RegisterAsync(RegisterInfo info);
    Task<MessageResult> ConfirmEmailAsync(ConfirmEmailInfo info);
    Task<MessageResult> ResendConfirmationAsync(EmailInfo info);
    Task<AuthResult> LoginAsync(LoginInfo info);

    /// <summary>Lets a logged-in web panel user pair the browser extension without typing the password again.</summary>
    Task<AuthResult> IssueExtensionTokenAsync(Guid userId);

    /// <summary>Rotates the refresh token. Reusing a rotated token revokes that client's sessions.</summary>
    Task<AuthResult> RefreshAsync(RefreshTokenInfo info);

    Task LogoutAsync(RefreshTokenInfo info);
    Task<MessageResult> ForgotPasswordAsync(EmailInfo info);

    /// <summary>Sets the new password, unlocks the account and revokes every session.</summary>
    Task<MessageResult> ResetPasswordAsync(ResetPasswordInfo info);

    Task<UserInfo> GetMeAsync(Guid userId, string scope);
}
