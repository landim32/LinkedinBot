using LinkedinBot.DTO.Models;
using Microsoft.AspNetCore.Identity;

namespace LinkedinBot.Infra.Interfaces.AppServices;

/// <summary>
/// SaaS: user accounts (ASP.NET Core Identity: password hashing, lockout, e-mail confirmation and password
/// reset tokens). Tokens returned/accepted here are URL-safe, ready to go in a link.
/// </summary>
public interface IUserAccountAppService
{
    Task<User?> FindByEmailAsync(string email);
    Task<User?> FindByIdAsync(Guid userId);

    /// <summary>Creates the user with a hashed password. Failure lists the password/e-mail rule errors.</summary>
    Task<IdentityResult> CreateAsync(User user, string password);

    Task<bool> IsLockedOutAsync(User user);
    Task<bool> CheckPasswordAsync(User user, string password);

    /// <summary>Counts a failed login (locks the account after too many).</summary>
    Task RegisterFailedLoginAsync(User user);

    /// <summary>Resets the failed login count.</summary>
    Task RegisterSuccessfulLoginAsync(User user);

    /// <summary>Resets the failed login count and ends any lockout.</summary>
    Task UnlockAsync(User user);

    Task<string> GenerateEmailConfirmationTokenAsync(User user);

    /// <summary>An unreadable token fails with the code "InvalidToken".</summary>
    Task<IdentityResult> ConfirmEmailAsync(User user, string token);

    Task<string> GeneratePasswordResetTokenAsync(User user);

    /// <summary>An unreadable or wrong token fails with the code "InvalidToken".</summary>
    Task<IdentityResult> ResetPasswordAsync(User user, string token, string newPassword);
}
