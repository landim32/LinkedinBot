using LinkedinBot.Domain.Services.Interfaces;
using LinkedinBot.DTO.Models;
using Microsoft.Extensions.Logging;

namespace LinkedinBot.Domain.Services;

public class JobAnalyzerService : IJobAnalyzerService
{
    private readonly IChatGptService _chatGptService;
    private readonly ILogger<JobAnalyzerService> _logger;

    public JobAnalyzerService(IChatGptService chatGptService, ILogger<JobAnalyzerService> logger)
    {
        _chatGptService = chatGptService;
        _logger = logger;
    }

    public Task<(bool ShouldApply, CompatibilityResult Result)> EvaluateJobAsync(JobListing job) =>
        EvaluateJobAsync(job, JobAnalyzerDefaults.COMPATIBILITY_THRESHOLD);

    public async Task<(bool ShouldApply, CompatibilityResult Result)> EvaluateJobAsync(JobListing job, double compatibilityThreshold)
    {
        _logger.LogInformation("Evaluating job: {Title} at {Company}", job.Title, job.Company);

        var result = await _chatGptService.AnalyzeJobCompatibilityAsync(job);

        var shouldApply = result.IsCompatible && result.ConfidenceScore >= compatibilityThreshold;

        // The AI reasoning and the matching skills describe the resume: they go to the job history, not to the
        // log (constitution, Princípio V).
        _logger.LogInformation(
            "Job: {Title} | Compatible: {Compatible} | Score: {Score:P0} | Apply: {ShouldApply}",
            job.Title,
            result.IsCompatible,
            result.ConfidenceScore,
            shouldApply);

        if (result.KeyMatchingSkills.Count > 0)
            _logger.LogDebug("Matching skills: {Count}", result.KeyMatchingSkills.Count);

        if (result.MissingRequirements.Count > 0)
            _logger.LogDebug("Missing requirements: {Missing}", string.Join(", ", result.MissingRequirements));

        return (shouldApply, result);
    }
}
