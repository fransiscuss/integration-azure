using FluentValidation;
using Microsoft.Extensions.Options;

namespace Integration.Core.Configuration;

/// <summary>Adapts a FluentValidation <see cref="IValidator{T}"/> to
/// <see cref="IValidateOptions{TOptions}"/> so connector options fail fast at host startup
/// (<c>ValidateOnStart</c>) instead of when the first message arrives — the source repo's
/// Zod schemas are only ever exercised per-invocation.</summary>
public sealed class FluentValidationOptions<TOptions>(IValidator<TOptions> validator, string? optionsName)
    : IValidateOptions<TOptions>
    where TOptions : class
{
    public ValidateOptionsResult Validate(string? name, TOptions options)
    {
        if (optionsName is not null && optionsName != name)
        {
            return ValidateOptionsResult.Skip;
        }

        var result = validator.Validate(options);
        return result.IsValid
            ? ValidateOptionsResult.Success
            : ValidateOptionsResult.Fail(result.Errors.Select(e => $"{e.PropertyName}: {e.ErrorMessage}"));
    }
}
