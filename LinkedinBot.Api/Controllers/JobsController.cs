using LinkedinBot.Domain.Saas.Services.Interfaces;
using LinkedinBot.DTO.Jobs;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace LinkedinBot.Api.Controllers;

/// <summary>
/// The logged-in user's jobs and their status flow (<c>Found → Analyzed → Incompatible | AutoApply | ManualPending →
/// Applied | Failed</c>), read only. The user comes only from the token: another user's job answers 404.
/// </summary>
[Route("api/jobs")]
[Tags("Jobs")]
[Authorize]
public class JobsController : LinkedinBotControllerBase
{
    private readonly IJobService _service;

    public JobsController(IJobService service) => _service = service;

    /// <summary>
    /// Lists jobs, most recently updated first. <c>status</c>: one or more of Found, Analyzed, Incompatible, AutoApply,
    /// ManualPending, Applied, Failed (comma separated). Optional <c>searchPreferenceId</c>, <c>page</c> (1 to 10000)
    /// and <c>pageSize</c> (1 to 100, default 20).
    /// </summary>
    [HttpGet]
    [ProducesResponseType<PagedResultInfo<UserJobInfo>>(StatusCodes.Status200OK)]
    [ProducesResponseType<ValidationProblemDetails>(StatusCodes.Status400BadRequest)]
    public Task<IActionResult> List([FromQuery] JobQueryInfo query) =>
        Execute(async () => Ok(await _service.ListAsync(query)));

    /// <summary>A job with its description and every status change (reason, score, date), oldest first.</summary>
    [HttpGet("{id:long}")]
    [ProducesResponseType<UserJobDetailInfo>(StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public Task<IActionResult> Get(long id) =>
        Execute(async () => Ok(await _service.GetAsync(id)));
}
