using LinkedinBot.DTO.Models;

namespace LinkedinBot.Domain.Services.Interfaces;

public interface IJobAnalyzerService
{
    /// <summary>Applies the local bot's threshold (<see cref="JobAnalyzerDefaults.COMPATIBILITY_THRESHOLD"/>).</summary>
    Task<(bool ShouldApply, CompatibilityResult Result)> EvaluateJobAsync(JobListing job);

    /// <summary>Same analysis with a given minimum confidence (0–1), e.g. the SaaS search's CompatibilityThreshold.</summary>
    Task<(bool ShouldApply, CompatibilityResult Result)> EvaluateJobAsync(JobListing job, double compatibilityThreshold);
}

public static class JobAnalyzerDefaults
{
    public const double COMPATIBILITY_THRESHOLD = 0.6;
}
