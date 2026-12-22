using LinkedinBot.Api.Auth;
using LinkedinBot.Api.Filters;
using LinkedinBot.Domain.Saas.Services.Interfaces;
using LinkedinBot.DTO.Resumes;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;

namespace LinkedinBot.Api.Controllers;

/// <summary>
/// The logged-in user's resume: PDF upload (text extraction + AI Markdown), review/edit of the Markdown, PDF
/// download and removal. The user comes only from the token.
/// </summary>
[Route("api/resume")]
[Tags("Resume")]
[Authorize]
public class ResumeController : LinkedinBotControllerBase
{
    private readonly IResumeService _service;

    public ResumeController(IResumeService service) => _service = service;

    /// <summary>Uploads (or replaces) the resume PDF, sent in the multipart field "file".</summary>
    [HttpPost]
    [Consumes("multipart/form-data")]
    [ResumeUploadSizeLimit]
    [EnableRateLimiting(RateLimitPolicies.RESUME)]
    [ProducesResponseType<ResumeInfo>(StatusCodes.Status201Created)]
    [ProducesResponseType<ResumeInfo>(StatusCodes.Status200OK)]
    public Task<IActionResult> Upload(IFormFile? file, CancellationToken cancellationToken) =>
        Execute(async () =>
        {
            await using var content = file?.OpenReadStream();
            var result = await _service.UploadAsync(content, file?.Length ?? 0, file?.FileName, cancellationToken);
            return result.Created ? CreatedAtAction(nameof(Get), null, result.Resume) : Ok(result.Resume);
        });

    [HttpGet]
    [ProducesResponseType<ResumeInfo>(StatusCodes.Status200OK)]
    public Task<IActionResult> Get() =>
        Execute(async () => Ok(await _service.GetAsync()));

    /// <summary>Saves the Markdown reviewed/edited by the user.</summary>
    [HttpPut("markdown")]
    [ProducesResponseType<ResumeInfo>(StatusCodes.Status200OK)]
    public Task<IActionResult> UpdateMarkdown([FromBody] ResumeMarkdownUpdateInfo info) =>
        Execute(async () => Ok(await _service.UpdateMarkdownAsync(info)));

    /// <summary>Re-runs the AI conversion (e.g. it failed on upload); discards manual edits.</summary>
    [HttpPost("markdown/regenerate")]
    [EnableRateLimiting(RateLimitPolicies.RESUME)]
    [ProducesResponseType<ResumeInfo>(StatusCodes.Status200OK)]
    public Task<IActionResult> RegenerateMarkdown(CancellationToken cancellationToken) =>
        Execute(async () => Ok(await _service.RegenerateMarkdownAsync(cancellationToken)));

    /// <summary>Downloads the PDF as an attachment.</summary>
    [HttpGet("file")]
    // Not [Produces("application/pdf")]: that filter also applies to the { message } error body, which cannot be
    // formatted as PDF, so a 404 became 406. Only the success response is documented as application/pdf.
    [ProducesResponseType(typeof(FileStreamResult), StatusCodes.Status200OK, "application/pdf")]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public Task<IActionResult> Download(CancellationToken cancellationToken) =>
        Execute(async () =>
        {
            var file = await _service.OpenFileAsync(cancellationToken);
            return File(file.Content, "application/pdf", file.FileName);
        });

    [HttpDelete]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    public Task<IActionResult> Delete(CancellationToken cancellationToken) =>
        Execute(async () =>
        {
            await _service.DeleteAsync(cancellationToken);
            return NoContent();
        });
}
