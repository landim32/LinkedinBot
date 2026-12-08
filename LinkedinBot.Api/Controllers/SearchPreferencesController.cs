using LinkedinBot.Domain.Saas.Services.Interfaces;
using LinkedinBot.DTO.SearchPreferences;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace LinkedinBot.Api.Controllers;

/// <summary>CRUD of the current user's job searches. Web panel only (default policy).</summary>
[Route("api/search-preferences")]
[Tags("Search preferences")]
[Authorize]
public class SearchPreferencesController : LinkedinBotControllerBase
{
    private readonly ISearchPreferenceService _service;

    public SearchPreferencesController(ISearchPreferenceService service) => _service = service;

    [HttpGet]
    public Task<IActionResult> List() =>
        Execute(async () => Ok(await _service.ListAsync()));

    [HttpGet("{id:guid}")]
    public Task<IActionResult> Get(Guid id) =>
        Execute(async () => Ok(await _service.GetAsync(id)));

    [HttpPost]
    public Task<IActionResult> Create([FromBody] SearchPreferenceInsertInfo info) =>
        Execute(async () =>
        {
            var created = await _service.CreateAsync(info);
            return Created($"/api/search-preferences/{created.Id}", created);
        });

    [HttpPut("{id:guid}")]
    public Task<IActionResult> Update(Guid id, [FromBody] SearchPreferenceInsertInfo info) =>
        Execute(async () => Ok(await _service.UpdateAsync(id, info)));

    [HttpDelete("{id:guid}")]
    public Task<IActionResult> Delete(Guid id) =>
        Execute(async () =>
        {
            await _service.DeleteAsync(id);
            return NoContent();
        });
}
