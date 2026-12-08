using System.Text;
using LinkedinBot.DTO.Models;
using LinkedinBot.Infra.Interfaces.AppServices;
using Microsoft.AspNetCore.Identity;
using Microsoft.IdentityModel.Tokens;

namespace LinkedinBot.Infra.Saas.AppServices;

/// <summary>
/// <see cref="IUserAccountAppService"/> over ASP.NET Core Identity's <see cref="UserManager{TUser}"/>.
/// E-mail confirmation / password reset tokens need token providers, registered by the host (Api).
/// </summary>
public class IdentityUserAccountAppService : IUserAccountAppService
{
    private const string InvalidTokenCode = "InvalidToken";

    private readonly UserManager<User> _userManager;

    public IdentityUserAccountAppService(UserManager<User> userManager)
    {
        _userManager = userManager;
    }

    public Task<User?> FindByEmailAsync(string email) => _userManager.FindByEmailAsync(email);

    public Task<User?> FindByIdAsync(Guid userId) => _userManager.FindByIdAsync(userId.ToString());

    public Task<IdentityResult> CreateAsync(User user, string password) => _userManager.CreateAsync(user, password);

    public Task<bool> IsLockedOutAsync(User user) => _userManager.IsLockedOutAsync(user);

    public Task<bool> CheckPasswordAsync(User user, string password) => _userManager.CheckPasswordAsync(user, password);

    public Task RegisterFailedLoginAsync(User user) => _userManager.AccessFailedAsync(user);

    public Task RegisterSuccessfulLoginAsync(User user) => _userManager.ResetAccessFailedCountAsync(user);

    public async Task UnlockAsync(User user)
    {
        await _userManager.ResetAccessFailedCountAsync(user);
        await _userManager.SetLockoutEndDateAsync(user, null);
    }

    public async Task<string> GenerateEmailConfirmationTokenAsync(User user) =>
        Encode(await _userManager.GenerateEmailConfirmationTokenAsync(user));

    public async Task<IdentityResult> ConfirmEmailAsync(User user, string token) =>
        Decode(token) is { } decoded ? await _userManager.ConfirmEmailAsync(user, decoded) : InvalidToken();

    public async Task<string> GeneratePasswordResetTokenAsync(User user) =>
        Encode(await _userManager.GeneratePasswordResetTokenAsync(user));

    public async Task<IdentityResult> ResetPasswordAsync(User user, string token, string newPassword) =>
        Decode(token) is { } decoded ? await _userManager.ResetPasswordAsync(user, decoded, newPassword) : InvalidToken();

    // Identity tokens contain characters that are not URL-safe.
    private static string Encode(string token) => Base64UrlEncoder.Encode(Encoding.UTF8.GetBytes(token));

    private static string? Decode(string? token)
    {
        if (string.IsNullOrEmpty(token))
            return null;
        try
        {
            return Encoding.UTF8.GetString(Base64UrlEncoder.DecodeBytes(token));
        }
        catch (Exception ex) when (ex is FormatException or ArgumentException)
        {
            return null;
        }
    }

    private static IdentityResult InvalidToken() =>
        IdentityResult.Failed(new IdentityError { Code = InvalidTokenCode, Description = "Invalid token." });
}
