using FluentValidation;
using LinkedinBot.Domain.Saas.Models;
using LinkedinBot.DTO.LinkedInSessions;

namespace LinkedinBot.Domain.Saas.Validators;

/// <summary>Input of PUT api/linkedin-session/credentials (skill dotnet-fluent-validation).</summary>
public class LinkedInCredentialsInfoValidator : AbstractValidator<LinkedInCredentialsInfo>
{
    public LinkedInCredentialsInfoValidator()
    {
        // The e-mail is stored trimmed; stop at the first failure so a null value never reaches the other checks.
        RuleFor(x => x.Email)
            .Cascade(CascadeMode.Stop)
            .NotEmpty().WithMessage("Email is required.")
            .Must(v => !string.IsNullOrWhiteSpace(v)).WithMessage("Email is required.")
            .Must(v => v.Trim().Length <= LinkedInSession.EMAIL_MAX_CHARACTERS)
            .WithMessage($"Email must have at most {LinkedInSession.EMAIL_MAX_CHARACTERS} characters.")
            .Must(v => IsEmail(v.Trim())).WithMessage("Email must be a valid e-mail address.");

        // The password is stored as typed (no trim).
        RuleFor(x => x.Password)
            .Cascade(CascadeMode.Stop)
            .NotEmpty().WithMessage("Password is required.")
            .MaximumLength(LinkedInSession.PASSWORD_MAX_CHARACTERS)
            .WithMessage($"Password must have at most {LinkedInSession.PASSWORD_MAX_CHARACTERS} characters.");
    }

    /// <summary>One "@" with text on both sides and no whitespace (LinkedIn checks the account itself).</summary>
    internal static bool IsEmail(string value)
    {
        var at = value.IndexOf('@');
        return at > 0 && at == value.LastIndexOf('@') && at < value.Length - 1 && !value.Any(char.IsWhiteSpace);
    }
}
