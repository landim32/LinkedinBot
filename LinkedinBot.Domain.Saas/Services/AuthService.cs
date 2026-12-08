using System.Net;
using System.Security.Cryptography;
using System.Text;
using LinkedinBot.Domain.Saas.Services.Interfaces;
using LinkedinBot.DTO.Auth;
using LinkedinBot.DTO.Exceptions;
using LinkedinBot.DTO.Models;
using LinkedinBot.Infra.Interfaces.AppServices;
using Microsoft.AspNetCore.Identity;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace LinkedinBot.Domain.Saas.Services;

public class AuthService : IAuthService
{
    public const string INVALID_CREDENTIALS = "Invalid e-mail or password.";
    public const string INVALID_TOKEN = "Invalid token.";
    public const string INVALID_REFRESH_TOKEN = "Invalid refresh token.";
    public const string INVALID_LINK = "Invalid or expired link.";
    public const string REGISTER_ACCEPTED = "If the e-mail can be used, a confirmation link was sent to it.";
    public const string RESEND_ACCEPTED = "If the account exists and is not confirmed, a new confirmation link was sent.";
    public const string FORGOT_ACCEPTED = "If the account exists, a password reset link was sent.";

    private const string InvalidTokenCode = "InvalidToken";

    private readonly IUserAccountAppService _accounts;
    private readonly IJwtTokenAppService _jwtToken;
    private readonly IRefreshTokenAppService _refreshTokens;
    private readonly IEmailAppService _email;
    private readonly JwtSettings _jwt;
    private readonly WebAppSettings _webApp;
    private readonly ILogger<AuthService> _logger;

    public AuthService(
        IUserAccountAppService accounts,
        IJwtTokenAppService jwtToken,
        IRefreshTokenAppService refreshTokens,
        IEmailAppService email,
        IOptions<JwtSettings> jwt,
        IOptions<WebAppSettings> webApp,
        ILogger<AuthService> logger)
    {
        _accounts = accounts;
        _jwtToken = jwtToken;
        _refreshTokens = refreshTokens;
        _email = email;
        _jwt = jwt.Value;
        _webApp = webApp.Value;
        _logger = logger;
    }

    /// <summary>SHA-256 of a refresh token: only the hash is stored.</summary>
    public static string HashToken(string token) =>
        Convert.ToBase64String(SHA256.HashData(Encoding.UTF8.GetBytes(token)));

    public async Task<MessageResult> RegisterAsync(RegisterInfo info)
    {
        var accepted = new MessageResult(REGISTER_ACCEPTED);

        if (await _accounts.FindByEmailAsync(info.Email) is not null)
        {
            _logger.LogInformation("Registration attempted for an existing e-mail.");
            return accepted;
        }

        var user = new User
        {
            Id = Guid.NewGuid(),
            UserName = info.Email,
            Email = info.Email,
            Name = info.Name?.Trim() ?? string.Empty,
            CreatedAt = DateTime.UtcNow
        };

        var result = await _accounts.CreateAsync(user, info.Password);
        if (!result.Succeeded)
            throw ToValidationException(result);

        _logger.LogInformation("User {UserId} registered.", user.Id);
        await SendConfirmationAsync(user);
        return accepted;
    }

    public async Task<MessageResult> ConfirmEmailAsync(ConfirmEmailInfo info)
    {
        var user = await _accounts.FindByIdAsync(info.UserId);
        if (user is null || string.IsNullOrEmpty(info.Token))
            throw new BadRequestException(INVALID_LINK);

        var result = await _accounts.ConfirmEmailAsync(user, info.Token);
        if (!result.Succeeded)
            throw new BadRequestException(INVALID_LINK);

        _logger.LogInformation("User {UserId} confirmed the e-mail.", user.Id);
        return new MessageResult("E-mail confirmed.");
    }

    public async Task<MessageResult> ResendConfirmationAsync(EmailInfo info)
    {
        var user = await _accounts.FindByEmailAsync(info.Email);
        if (user is not null && !user.EmailConfirmed)
            await SendConfirmationAsync(user);

        return new MessageResult(RESEND_ACCEPTED);
    }

    public async Task<AuthResult> LoginAsync(LoginInfo info)
    {
        var scope = string.IsNullOrEmpty(info.Client) ? AuthScopes.Web : info.Client.ToLowerInvariant();
        if (!AuthScopes.IsValid(scope))
            throw new BadRequestException("Client must be 'web' or 'extension'.");

        var user = await _accounts.FindByEmailAsync(info.Email);
        if (user is null || await _accounts.IsLockedOutAsync(user))
            throw new UnauthorizedException(INVALID_CREDENTIALS);

        if (!await _accounts.CheckPasswordAsync(user, info.Password))
        {
            await _accounts.RegisterFailedLoginAsync(user);
            _logger.LogWarning("Failed login for user {UserId}.", user.Id);
            throw new UnauthorizedException(INVALID_CREDENTIALS);
        }

        // Only revealed after a correct password.
        if (!user.EmailConfirmed)
            throw new ForbiddenException("E-mail not confirmed.");

        await _accounts.RegisterSuccessfulLoginAsync(user);
        _logger.LogInformation("User {UserId} logged in ({Scope}).", user.Id, scope);
        return await IssueAsync(user, scope);
    }

    public async Task<AuthResult> IssueExtensionTokenAsync(Guid userId)
    {
        var user = await _accounts.FindByIdAsync(userId) ?? throw new UnauthorizedException(INVALID_TOKEN);

        _logger.LogInformation("User {UserId} issued an extension token.", user.Id);
        return await IssueAsync(user, AuthScopes.Extension);
    }

    public async Task<AuthResult> RefreshAsync(RefreshTokenInfo info)
    {
        var now = DateTime.UtcNow;

        var stored = await _refreshTokens.FindByHashAsync(HashToken(info.RefreshToken ?? string.Empty))
            ?? throw new UnauthorizedException(INVALID_REFRESH_TOKEN);

        if (stored.ReplacedByTokenHash is not null)
        {
            // An already rotated token was used again: assume it leaked and end that client's sessions.
            var revoked = await _refreshTokens.RevokeAllAsync(stored.UserId, stored.Scope, now);
            _logger.LogWarning("Reuse of revoked refresh token for user {UserId}; revoked {Count} token(s).",
                stored.UserId, revoked);
            throw new UnauthorizedException(INVALID_REFRESH_TOKEN);
        }

        // Expired, or revoked by logout / password reset.
        if (!stored.IsActive(now))
            throw new UnauthorizedException(INVALID_REFRESH_TOKEN);

        var user = await _accounts.FindByIdAsync(stored.UserId);
        if (user is null || !user.EmailConfirmed || await _accounts.IsLockedOutAsync(user))
            throw new UnauthorizedException(INVALID_REFRESH_TOKEN);

        return await IssueAsync(user, stored.Scope, replaced: stored);
    }

    public async Task LogoutAsync(RefreshTokenInfo info)
    {
        var stored = await _refreshTokens.FindByHashAsync(HashToken(info.RefreshToken ?? string.Empty));
        if (stored is not null && stored.IsActive(DateTime.UtcNow))
        {
            stored.RevokedAt = DateTime.UtcNow;
            await _refreshTokens.UpdateAsync(stored);
        }
    }

    public async Task<MessageResult> ForgotPasswordAsync(EmailInfo info)
    {
        var user = await _accounts.FindByEmailAsync(info.Email);
        if (user is not null && user.EmailConfirmed)
        {
            var token = await _accounts.GeneratePasswordResetTokenAsync(user);
            var link = $"{_webApp.BaseUrl.TrimEnd('/')}/reset-password" +
                       $"?email={Uri.EscapeDataString(user.Email!)}&token={token}";
            await _email.SendAsync(user.Email!, "Redefinição de senha - LinkedinBot",
                $"<p>Olá, {WebUtility.HtmlEncode(user.Name)}!</p>" +
                $"<p>Para redefinir sua senha, acesse: <a href=\"{link}\">{link}</a></p>" +
                "<p>Se você não pediu isso, ignore este e-mail.</p>");
        }

        return new MessageResult(FORGOT_ACCEPTED);
    }

    public async Task<MessageResult> ResetPasswordAsync(ResetPasswordInfo info)
    {
        var user = await _accounts.FindByEmailAsync(info.Email);
        if (user is null || string.IsNullOrEmpty(info.Token))
            throw new BadRequestException(INVALID_LINK);

        var result = await _accounts.ResetPasswordAsync(user, info.Token, info.NewPassword);
        if (!result.Succeeded)
        {
            // Password rule errors are useful to the user; token errors are reported generically.
            if (result.Errors.Any(e => e.Code == InvalidTokenCode))
                throw new BadRequestException(INVALID_LINK);
            throw ToValidationException(result);
        }

        await _accounts.UnlockAsync(user);
        var revoked = await _refreshTokens.RevokeAllAsync(user.Id, scope: null, DateTime.UtcNow);
        _logger.LogInformation("User {UserId} reset the password; revoked {Count} session(s).", user.Id, revoked);

        return new MessageResult("Password changed. Please log in again.");
    }

    public async Task<UserInfo> GetMeAsync(Guid userId, string scope)
    {
        var user = await _accounts.FindByIdAsync(userId) ?? throw new UnauthorizedException(INVALID_TOKEN);
        return new UserInfo(user.Id, user.Email ?? string.Empty, user.Name, scope);
    }

    /// <summary>Issues a new token pair. If <paramref name="replaced"/> is given it is revoked (rotation).</summary>
    private async Task<AuthResult> IssueAsync(User user, string scope, RefreshToken? replaced = null)
    {
        var now = DateTime.UtcNow;
        var (accessToken, accessExpiresAt) = _jwtToken.Generate(user.Id, user.Email ?? string.Empty, user.Name, scope);

        var refreshValue = Base64Url(RandomNumberGenerator.GetBytes(64));
        var refreshDays = scope == AuthScopes.Extension ? _jwt.ExtensionRefreshTokenDays : _jwt.RefreshTokenDays;
        var refresh = new RefreshToken
        {
            Id = Guid.NewGuid(),
            UserId = user.Id,
            TokenHash = HashToken(refreshValue),
            Scope = scope,
            CreatedAt = now,
            ExpiresAt = now.AddDays(refreshDays)
        };
        await _refreshTokens.AddAsync(refresh);

        if (replaced is not null)
        {
            replaced.RevokedAt = now;
            replaced.ReplacedByTokenHash = refresh.TokenHash;
            await _refreshTokens.UpdateAsync(replaced);
        }

        return new AuthResult(accessToken, accessExpiresAt, refreshValue, refresh.ExpiresAt, scope);
    }

    private async Task SendConfirmationAsync(User user)
    {
        var token = await _accounts.GenerateEmailConfirmationTokenAsync(user);
        var link = $"{_webApp.BaseUrl.TrimEnd('/')}/confirm-email?userId={user.Id}&token={token}";
        await _email.SendAsync(user.Email!, "Confirme seu e-mail - LinkedinBot",
            $"<p>Olá, {WebUtility.HtmlEncode(user.Name)}!</p>" +
            $"<p>Confirme seu e-mail acessando: <a href=\"{link}\">{link}</a></p>");
    }

    private static ValidationException ToValidationException(IdentityResult result) =>
        new(result.Errors
            .GroupBy(e => e.Code)
            .ToDictionary(g => g.Key, g => g.Select(e => e.Description).ToArray()));

    private static string Base64Url(byte[] bytes) =>
        Convert.ToBase64String(bytes).TrimEnd('=').Replace('+', '-').Replace('/', '_');
}
