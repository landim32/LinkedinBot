using LinkedinBot.Api.Auth;
using LinkedinBot.Domain.Saas.Services.Interfaces;
using LinkedinBot.DTO.Jobs;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace LinkedinBot.Api.Controllers;

/// <summary>The current user's jobs and their status flow. Web panel or extension (read only).</summary>
[Route("api/jobs")]
[Tags("Jobs")]
[Authorize(Policy = AuthPolicies.Extension)]
public class JobsController : LinkedinBotControllerBase
{
    private readonly IJobService _service;

    public JobsController(IJobService service) => _service = service;

    /// <summary>
    /// Lists jobs, most recently updated first. <c>status</c>: one or more of Found, Analyzed, Incompatible,
    /// AutoApply, ManualPending, Applied, Failed (comma separated). Optional <c>searchPreferenceId</c>, <c>page</c>, <c>pageSize</c> (max 100).
    /// </summary>
    [HttpGet]
    public Task<IActionResult> List([FromQuery] JobQueryInfo query) =>
        Execute(async () => Ok(await _service.ListAsync(query)));

    /// <summary>A job with its description and every status transition (reason, score, date).</summary>
    [HttpGet("{id:int}")]
    public Task<IActionResult> Get(int id) =>
        Execute(async () => Ok(await _service.GetAsync(id)));
}
