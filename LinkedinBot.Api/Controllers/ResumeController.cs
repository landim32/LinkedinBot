using LinkedinBot.Api.Auth;
using LinkedinBot.Api.Filters;
using LinkedinBot.Domain.Saas.Services.Interfaces;
using LinkedinBot.DTO.Resumes;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;

namespace LinkedinBot.Api.Controllers;

/// <summary>
/// The current user's resume: PDF upload (text extraction + AI markdown), review/edit of the markdown,
/// PDF download and removal. Web panel only (default policy).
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
    [ResumeUploadSizeLimit]
    [EnableRateLimiting(RateLimitPolicies.ResumeUpload)]
    public Task<IActionResult> Upload(IFormFile? file, CancellationToken cancellationToken) =>
        Execute(async () =>
        {
            await using var content = file?.OpenReadStream();
            var result = await _service.UploadAsync(content, file?.Length ?? 0, file?.FileName, cancellationToken);
            return result.Created ? Created("/api/resume", result.Resume) : Ok(result.Resume);
        });

    [HttpGet]
    public Task<IActionResult> Get() =>
        Execute(async () => Ok(await _service.GetAsync()));

    [HttpPut("markdown")]
    public Task<IActionResult> UpdateMarkdown([FromBody] ResumeMarkdownUpdateInfo info) =>
        Execute(async () => Ok(await _service.UpdateMarkdownAsync(info)));

    /// <summary>Re-runs the AI conversion (e.g. it failed on upload); discards manual edits.</summary>
    [HttpPost("markdown/regenerate")]
    [EnableRateLimiting(RateLimitPolicies.ResumeUpload)]
    public Task<IActionResult> RegenerateMarkdown(CancellationToken cancellationToken) =>
        Execute(async () => Ok(await _service.RegenerateMarkdownAsync(cancellationToken)));

    [HttpGet("file")]
    public Task<IActionResult> Download(CancellationToken cancellationToken) =>
        Execute(async () =>
        {
            var file = await _service.OpenFileAsync(cancellationToken);
            return File(file.Content, "application/pdf", file.FileName);
        });

    [HttpDelete]
    public Task<IActionResult> Delete(CancellationToken cancellationToken) =>
        Execute(async () =>
        {
            await _service.DeleteAsync(cancellationToken);
            return NoContent();
        });
}
