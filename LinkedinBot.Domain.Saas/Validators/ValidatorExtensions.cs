using FluentValidation;
using AppValidationException = LinkedinBot.DTO.Exceptions.ValidationException;

namespace LinkedinBot.Domain.Saas.Validators;

public static class ValidatorExtensions
{
    /// <summary>
    /// Runs the validator and throws the business <see cref="AppValidationException"/> (400 ValidationProblem in the
    /// API) with the errors per field. Field names are camelCase, like the JSON of the API.
    /// </summary>
    public static async Task ValidateOrThrowAsync<T>(this IValidator<T> validator, T instance)
    {
        ArgumentNullException.ThrowIfNull(instance);

        var result = await validator.ValidateAsync(instance);
        if (result.IsValid)
            return;

        var errors = result.Errors
            .GroupBy(e => ToCamelCase(e.PropertyName))
            .ToDictionary(g => g.Key, g => g.Select(e => e.ErrorMessage).Distinct().ToArray());
        throw new AppValidationException(errors);
    }

    private static string ToCamelCase(string name) =>
        string.IsNullOrEmpty(name) ? name : char.ToLowerInvariant(name[0]) + name[1..];
}
