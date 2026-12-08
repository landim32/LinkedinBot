using LinkedinBot.Api.Auth;
using LinkedinBot.Domain.Saas.Services.Interfaces;
using LinkedinBot.DTO.Auth;
using LinkedinBot.Api.Extensions;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;

namespace LinkedinBot.Api.Controllers;

/// <summary>
/// Account endpoints. Authorization is set per action (no class-level [Authorize]): a class-level policy would
/// be combined with the extension policy of /me and block extension tokens. Anything not marked falls back to
/// the web-only fallback policy.
/// </summary>
[Route("api/auth")]
[Tags("Auth")]
[EnableRateLimiting(RateLimitPolicies.Auth)]
public class AuthController : LinkedinBotControllerBase
{
    private readonly IAuthService _authService;

    public AuthController(IAuthService authService) => _authService = authService;

    [HttpPost("register")]
    [AllowAnonymous]
    public Task<IActionResult> Register([FromBody] RegisterInfo info) =>
        Execute(async () => Accepted(await _authService.RegisterAsync(info)));

    [HttpPost("confirm-email")]
    [AllowAnonymous]
    public Task<IActionResult> ConfirmEmail([FromBody] ConfirmEmailInfo info) =>
        Execute(async () => Ok(await _authService.ConfirmEmailAsync(info)));

    [HttpPost("resend-confirmation")]
    [AllowAnonymous]
    public Task<IActionResult> ResendConfirmation([FromBody] EmailInfo info) =>
        Execute(async () => Accepted(await _authService.ResendConfirmationAsync(info)));

    [HttpPost("login")]
    [AllowAnonymous]
    public Task<IActionResult> Login([FromBody] LoginInfo info) =>
        Execute(async () => Ok(await _authService.LoginAsync(info)));

    [HttpPost("refresh")]
    [AllowAnonymous]
    public Task<IActionResult> Refresh([FromBody] RefreshTokenInfo info) =>
        Execute(async () => Ok(await _authService.RefreshAsync(info)));

    [HttpPost("logout")]
    [AllowAnonymous]
    public Task<IActionResult> Logout([FromBody] RefreshTokenInfo info) =>
        Execute(async () =>
        {
            await _authService.LogoutAsync(info);
            return NoContent();
        });

    [HttpPost("forgot-password")]
    [AllowAnonymous]
    public Task<IActionResult> ForgotPassword([FromBody] EmailInfo info) =>
        Execute(async () => Accepted(await _authService.ForgotPasswordAsync(info)));

    [HttpPost("reset-password")]
    [AllowAnonymous]
    public Task<IActionResult> ResetPassword([FromBody] ResetPasswordInfo info) =>
        Execute(async () => Ok(await _authService.ResetPasswordAsync(info)));

    /// <summary>Web panel only: pairs the browser extension with the logged-in account.</summary>
    [HttpPost("extension-token")]
    [Authorize]
    public Task<IActionResult> ExtensionToken() =>
        Execute(async () => Ok(await _authService.IssueExtensionTokenAsync(CurrentUserId)));

    /// <summary>Web panel or extension.</summary>
    [HttpGet("me")]
    [Authorize(Policy = AuthPolicies.Extension)]
    public Task<IActionResult> Me() =>
        Execute(async () => Ok(await _authService.GetMeAsync(CurrentUserId, User.GetScope())));
}
