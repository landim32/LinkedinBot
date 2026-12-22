using LinkedinBot.DTO.Models;

namespace LinkedinBot.Domain.Saas.Models;

/// <summary>
/// SaaS: a form question the bot left unanswered on a pending job (table saas.job_unanswered_questions). Only the
/// question and the offered options are stored, never an answer.
/// </summary>
public class JobUnansweredQuestion
{
    public const int QUESTION_MAX_LENGTH = 500;
    public const int MAX_PER_JOB = 20;
    public const int MAX_OPTIONS = 20;
    public const int OPTION_MAX_LENGTH = 200;

    /// <summary>Fits the worst case (every option character escaped in JSON), so the JSON is never cut.</summary>
    public const int OPTIONS_MAX_LENGTH = 24576;

    public long JobUnansweredQuestionId { get; set; }
    public long UserId { get; set; }
    public long UserJobId { get; set; }

    /// <summary>Order in the form step, starting at 1.</summary>
    public int Position { get; set; }

    public string Question { get; set; } = string.Empty;
    public FormFieldType FieldType { get; set; } = FormFieldType.Unknown;

    /// <summary>JSON array; null when the field has no options.</summary>
    public string? Options { get; set; }
}
