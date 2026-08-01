using System.Text.RegularExpressions;
using FluentValidation;
using Microsoft.Extensions.Configuration;
using Subscription.Routing;

namespace Subscription.Options;

public sealed class SubscriptionOptionsValidator : AbstractValidator<SubscriptionOptions>
{
    private static readonly string[] RequiredGroups = ["container", "publisher", "interface", "file"];

    public SubscriptionOptionsValidator(IConfiguration configuration)
    {
        RuleFor(x => x.SubjectPattern)
            .NotEmpty()
            .Must(CompileWithRequiredGroups)
            .WithMessage("SubjectPattern must be a valid regex with named groups: container, publisher, interface, file.");

        RuleFor(x => x.Routes)
            .NotEmpty()
            .Must(HaveSingleTrailingOtherwise)
            .WithMessage("Routes may contain at most one entry without a 'when' (the otherwise), and it must be last.");

        RuleForEach(x => x.Routes).ChildRules(route =>
        {
            route.RuleFor(r => r.Then).NotEmpty();
            route.RuleFor(r => r.When)
                .Must(when => RoutePredicate.IsValid(when!))
                .When(r => r.When is not null)
                .WithMessage("'when' must match the grammar: path != null, path == null or path == 'literal'.");
            route.RuleFor(r => r.Then)
                .Must(then => !string.IsNullOrEmpty(configuration[then]))
                .WithMessage(r => $"'then' references app setting '{r.Then}', which is not configured.");
        });
    }

    private static bool CompileWithRequiredGroups(string pattern)
    {
        try
        {
            var regex = new Regex(pattern, RegexOptions.CultureInvariant, TimeSpan.FromSeconds(1));
            return RequiredGroups.All(regex.GetGroupNames().Contains);
        }
        catch (ArgumentException)
        {
            return false;
        }
    }

    private static bool HaveSingleTrailingOtherwise(IReadOnlyList<RouteConfig> routes)
    {
        var otherwiseIndexes = routes
            .Select(static (route, index) => (route, index))
            .Where(static x => x.route.When is null)
            .Select(static x => x.index)
            .ToList();
        return otherwiseIndexes.Count == 0 || (otherwiseIndexes.Count == 1 && otherwiseIndexes[0] == routes.Count - 1);
    }
}
