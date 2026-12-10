using LinkedinBot.Domain.Saas.Services.Interfaces;
using LinkedinBot.DTO.LinkedInSessions;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace LinkedinBot.Api.Controllers;

/// <summary>
/// The logged-in user's LinkedIn session for the cloud bot. Preferred: the Playwright storage state (cookies), sent by
/// the web panel or the browser extension with the same JWT, so no password is stored. The user comes only from the
/// token; secrets are never returned.
/// </summary>
[Route("api/linkedin-session")]
[Tags("LinkedIn session")]
[Authorize]
public class LinkedInSessionController : LinkedinBotControllerBase
{
    private readonly ILinkedInSessionService _service;

    public LinkedInSessionController(ILinkedInSessionService service) => _service = service;

    /// <summary>Status of the session (cookie expiry, whether credentials exist, masked e-mail), never secrets.</summary>
    [HttpGet]
    [ProducesResponseType<LinkedInSessionInfo>(StatusCodes.Status200OK)]
    public Task<IActionResult> Get() =>
        Execute(async () => Ok(await _service.GetAsync()));

    /// <summary>
    /// Saves a Playwright storage state, <c>{ "cookies": [...], "origins": [...] }</c> (raw JSON body, up to 256 KB).
    /// Only LinkedIn cookies/origins are kept; the li_at login cookie is required.
    /// </summary>
    [HttpPut("storage-state")]
    [Consumes("application/json")]
    [ProducesResponseType<LinkedInSessionInfo>(StatusCodes.Status200OK)]
    public Task<IActionResult> SaveStorageState(CancellationToken cancellationToken) =>
        Execute(async () => Ok(await _service.SaveStorageStateAsync(Request.Body, cancellationToken)));

    /// <summary>Optional: stores the LinkedIn e-mail and password (encrypted).</summary>
    [HttpPut("credentials")]
    [ProducesResponseType<LinkedInSessionInfo>(StatusCodes.Status200OK)]
    public Task<IActionResult> SaveCredentials([FromBody] LinkedInCredentialsInfo info) =>
        Execute(async () => Ok(await _service.SaveCredentialsAsync(info)));

    /// <summary>Removes only the stored e-mail and password.</summary>
    [HttpDelete("credentials")]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    public Task<IActionResult> DeleteCredentials() =>
        Execute(async () =>
        {
            await _service.DeleteCredentialsAsync();
            return NoContent();
        });

    /// <summary>Disconnects: removes the storage state and the credentials.</summary>
    [HttpDelete]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    public Task<IActionResult> Delete() =>
        Execute(async () =>
        {
            await _service.DeleteAsync();
            return NoContent();
        });
}
