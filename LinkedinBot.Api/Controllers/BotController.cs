using LinkedinBot.Domain.Saas.Services.Interfaces;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace LinkedinBot.Api.Controllers;

/// <summary>The current user's cloud bot: status (next runs, recent runs), pause and resume. Web panel only.</summary>
[Route("api/bot")]
[Tags("Bot")]
[Authorize]
public class BotController : LinkedinBotControllerBase
{
    private readonly IBotService _service;

    public BotController(IBotService service) => _service = service;

    [HttpGet]
    public Task<IActionResult> GetStatus() =>
        Execute(async () => Ok(await _service.GetStatusAsync()));

    [HttpPost("pause")]
    public Task<IActionResult> Pause() =>
        Execute(async () => Ok(await _service.PauseAsync()));

    [HttpPost("resume")]
    public Task<IActionResult> Resume() =>
        Execute(async () => Ok(await _service.ResumeAsync()));
}
