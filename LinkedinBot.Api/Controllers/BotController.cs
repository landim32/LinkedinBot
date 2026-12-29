using LinkedinBot.Domain.Saas.Services.Interfaces;
using LinkedinBot.DTO.Bot;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace LinkedinBot.Api.Controllers;

/// <summary>
/// The logged-in user's cloud bot: status (next run of each search, latest runs), pause and resume. The user comes
/// only from the token.
/// </summary>
[Route("api/bot")]
[Tags("Bot")]
[Authorize]
public class BotController : LinkedinBotControllerBase
{
    private readonly IBotService _service;

    public BotController(IBotService service) => _service = service;

    /// <summary>Pause switch, lost LinkedIn access, the next run of each search and the latest runs (most recent first).</summary>
    [HttpGet]
    [ProducesResponseType<BotStatusInfo>(StatusCodes.Status200OK)]
    public Task<IActionResult> GetStatus() =>
        Execute(async () => Ok(await _service.GetStatusAsync()));

    /// <summary>Pauses the bot: no new runs start; queued runs and retries are skipped. A run in progress finishes.</summary>
    [HttpPost("pause")]
    [ProducesResponseType<BotStatusInfo>(StatusCodes.Status200OK)]
    public Task<IActionResult> Pause() =>
        Execute(async () => Ok(await _service.PauseAsync()));

    /// <summary>
    /// Resumes the bot, also after a lost LinkedIn access (the next run checks it again): due searches are queued
    /// again by the next dispatch (within a minute).
    /// </summary>
    [HttpPost("resume")]
    [ProducesResponseType<BotStatusInfo>(StatusCodes.Status200OK)]
    public Task<IActionResult> Resume() =>
        Execute(async () => Ok(await _service.ResumeAsync()));
}
