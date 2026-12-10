using LinkedinBot.Api.Auth;
using LinkedinBot.Domain.Saas.Services.Interfaces;
using LinkedinBot.DTO.Auth;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;

namespace LinkedinBot.Api.Controllers;

/// <summary>Accounts (skill dotnet-auth): register, login and the logged-in user.</summary>
[Route("api/auth")]
[Tags("Auth")]
[Authorize]
public class AuthController : LinkedinBotControllerBase
{
    private readonly IAuthService _authService;

    public AuthController(IAuthService authService) => _authService = authService;

    [HttpPost("register")]
    [AllowAnonymous]
    [EnableRateLimiting(RateLimitPolicies.AUTH)]
    [ProducesResponseType<AuthResult>(StatusCodes.Status201Created)]
    public Task<IActionResult> Register([FromBody] RegisterInfo info) =>
        Execute(async () => StatusCode(StatusCodes.Status201Created, await _authService.RegisterAsync(info)));

    [HttpPost("login")]
    [AllowAnonymous]
    [EnableRateLimiting(RateLimitPolicies.AUTH)]
    [ProducesResponseType<AuthResult>(StatusCodes.Status200OK)]
    public Task<IActionResult> Login([FromBody] LoginInfo info) =>
        Execute(async () => Ok(await _authService.LoginAsync(info)));

    [HttpGet("me")]
    [ProducesResponseType<UserInfo>(StatusCodes.Status200OK)]
    public Task<IActionResult> Me() =>
        Execute(async () => Ok(await _authService.GetMeAsync(CurrentUserId)));
}
