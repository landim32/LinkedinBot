using LinkedinBot.Domain.Saas.Services.Interfaces;
using LinkedinBot.DTO.SearchPreferences;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace LinkedinBot.Api.Controllers;

/// <summary>
/// CRUD of the logged-in user's job searches (up to 10). The user comes only from the token: another user's
/// search answers 404.
/// </summary>
[Route("api/search-preferences")]
[Tags("Search preferences")]
[Authorize]
public class SearchPreferencesController : LinkedinBotControllerBase
{
    private readonly ISearchPreferenceService _service;

    public SearchPreferencesController(ISearchPreferenceService service) => _service = service;

    [HttpGet]
    [ProducesResponseType<IReadOnlyList<SearchPreferenceInfo>>(StatusCodes.Status200OK)]
    public Task<IActionResult> List() =>
        Execute(async () => Ok(await _service.ListAsync()));

    [HttpGet("{id:long}")]
    [ProducesResponseType<SearchPreferenceInfo>(StatusCodes.Status200OK)]
    public Task<IActionResult> Get(long id) =>
        Execute(async () => Ok(await _service.GetAsync(id)));

    [HttpPost]
    [ProducesResponseType<SearchPreferenceInfo>(StatusCodes.Status201Created)]
    public Task<IActionResult> Create([FromBody] SearchPreferenceInsertInfo info) =>
        Execute(async () =>
        {
            var created = await _service.CreateAsync(info);
            return CreatedAtAction(nameof(Get), new { id = created.SearchPreferenceId }, created);
        });

    [HttpPut("{id:long}")]
    [ProducesResponseType<SearchPreferenceInfo>(StatusCodes.Status200OK)]
    public Task<IActionResult> Update(long id, [FromBody] SearchPreferenceInsertInfo info) =>
        Execute(async () => Ok(await _service.UpdateAsync(id, info)));

    [HttpDelete("{id:long}")]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    public Task<IActionResult> Delete(long id) =>
        Execute(async () =>
        {
            await _service.DeleteAsync(id);
            return NoContent();
        });
}
