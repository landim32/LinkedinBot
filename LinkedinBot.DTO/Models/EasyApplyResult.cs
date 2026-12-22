namespace LinkedinBot.DTO.Models;

/// <summary>How an Easy Apply attempt ended.</summary>
public enum EasyApplyOutcome
{
    Applied = 1,

    /// <summary>A step without any known action button.</summary>
    UnrecognizedStep = 2,

    /// <summary>The form kept refusing the bot's answers.</summary>
    AnswersRejected = 3,

    /// <summary>The step limit was reached before the submit button.</summary>
    StepLimitReached = 4,

    /// <summary>A technical failure before the application was sent: it may be tried again.</summary>
    TechnicalError = 5,

    /// <summary>A failure while sending: the application may have been sent.</summary>
    SubmissionUnconfirmed = 6
}

/// <summary>Kind of a form field. Stored as integer, starting at 1.</summary>
public enum FormFieldType
{
    Text = 1,
    Number = 2,
    LongText = 3,
    Select = 4,
    SingleChoice = 5,
    Unknown = 6
}

/// <summary>A question the bot left unanswered. Never holds an answer or a field value.</summary>
public record FormQuestion(string Text, FormFieldType Type, IReadOnlyList<string> Options);

/// <summary>Result of one Easy Apply attempt. Never holds answers or field values.</summary>
public record EasyApplyResult(EasyApplyOutcome Outcome)
{
    /// <summary>Form step where the bot stopped, starting at 1.</summary>
    public int? Step { get; init; }

    public IReadOnlyList<FormQuestion> Questions { get; init; } = [];

    /// <summary>The half-filled application was discarded. Only meaningful when the bot gave up.</summary>
    public bool DiscardConfirmed { get; init; }
}
