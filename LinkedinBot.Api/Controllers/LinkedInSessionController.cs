using LinkedinBot.Api.Auth;
using LinkedinBot.Domain.Saas.Services.Interfaces;
using LinkedinBot.DTO.LinkedInSessions;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace LinkedinBot.Api.Controllers;

/// <summary>
/// The user's LinkedIn session for the cloud bot. Authorization is set per action (no class-level [Authorize]):
/// a class-level policy would be combined with the extension policy and block extension tokens.
/// </summary>
[Route("api/linkedin-session")]
[Tags("LinkedIn session")]
public class LinkedInSessionController : LinkedinBotControllerBase
{
    private readonly ILinkedInSessionService _service;

    public LinkedInSessionController(ILinkedInSessionService service) => _service = service;

    /// <summary>Web panel or extension.</summary>
    [HttpGet]
    [Authorize(Policy = AuthPolicies.Extension)]
    public Task<IActionResult> GetStatus() =>
        Execute(async () => Ok(await _service.GetStatusAsync()));

    /// <summary>
    /// Web panel or extension (the extension can read the LinkedIn cookies of the user's own browser).
    /// Body: a Playwright storage state, { "cookies": [...], "origins": [...] }.
    /// </summary>
    [HttpPut("storage-state")]
    [Authorize(Policy = AuthPolicies.Extension)]
    public Task<IActionResult> SaveStorageState(CancellationToken cancellationToken) =>
        Execute(async () => Ok(await _service.SaveStorageStateAsync(Request.Body, Request.ContentLength, cancellationToken)));

    /// <summary>Web panel only.</summary>
    [HttpPut("credentials")]
    [Authorize]
    public Task<IActionResult> SaveCredentials([FromBody] LinkedInCredentialsInfo info) =>
        Execute(async () => Ok(await _service.SaveCredentialsAsync(info)));

    /// <summary>Web panel only.</summary>
    [HttpDelete("credentials")]
    [Authorize]
    public Task<IActionResult> DeleteCredentials() =>
        Execute(async () =>
        {
            await _service.DeleteCredentialsAsync();
            return NoContent();
        });

    /// <summary>Disconnect: removes cookies and credentials. Web panel or extension.</summary>
    [HttpDelete]
    [Authorize(Policy = AuthPolicies.Extension)]
    public Task<IActionResult> Delete() =>
        Execute(async () =>
        {
            await _service.DeleteAsync();
            return NoContent();
        });
}
