using FluentValidation;
using LinkedinBot.Domain.Saas.Models;
using LinkedinBot.DTO.Resumes;

namespace LinkedinBot.Domain.Saas.Validators;

/// <summary>Input of PUT api/resume/markdown (skill dotnet-fluent-validation).</summary>
public class ResumeMarkdownUpdateInfoValidator : AbstractValidator<ResumeMarkdownUpdateInfo>
{
    public ResumeMarkdownUpdateInfoValidator()
    {
        // Stop at the first failure: a null/empty value must not reach the length check.
        RuleFor(x => x.Markdown)
            .Cascade(CascadeMode.Stop)
            .NotEmpty().WithMessage("Markdown is required.")
            .Must(v => !string.IsNullOrWhiteSpace(v)).WithMessage("Markdown is required.")
            .Must(v => v.Trim().Length <= UserResume.MARKDOWN_MAX_CHARACTERS)
            .WithMessage($"Markdown must have at most {UserResume.MARKDOWN_MAX_CHARACTERS} characters.");
    }
}
