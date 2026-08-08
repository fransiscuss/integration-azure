using FluentValidation;
using Integration.Connectors.Http.Auth;

namespace ApiDelivery.Options;

public sealed record ApiDeliveryOptions
{
    /// <summary>Target API base URL. Page POSTs go to <c>Endpoint</c> + <c>PagePath</c>.</summary>
    public required string Endpoint { get; init; }

    /// <summary>Path appended to <see cref="Endpoint"/> for each page POST.</summary>
    public string PagePath { get; init; } = "/records";

    public OutboundAuthOptions Auth { get; init; } = new();

    public IReadOnlyDictionary<string, string> Headers { get; init; } = new Dictionary<string, string>();

    public int PageSize { get; init; } = 500;

    /// <summary>Status codes treated as a delivered page.</summary>
    public int[] SuccessStatusCodes { get; init; } = [200, 201, 202, 204];

    /// <summary>Non-success codes that end the orchestration immediately as failed, without
    /// spending retry attempts. Unlisted non-success codes are retried per <see cref="Retry"/>.</summary>
    public int[] TerminalStatusCodes { get; init; } = [400, 401, 403, 404, 409, 422];

    public RetryOptions Retry { get; init; } = new();
}

public sealed record RetryOptions
{
    public int MaxAttempts { get; init; } = 3;

    public TimeSpan InitialInterval { get; init; } = TimeSpan.FromSeconds(5);

    public double BackoffCoefficient { get; init; } = 2.0;
}

public sealed class ApiDeliveryOptionsValidator : AbstractValidator<ApiDeliveryOptions>
{
    public ApiDeliveryOptionsValidator()
    {
        RuleFor(x => x.Endpoint).NotEmpty();
        RuleFor(x => x.PagePath).NotEmpty();
        RuleFor(x => x.PageSize).GreaterThan(0);
        RuleFor(x => x.SuccessStatusCodes).NotEmpty();
        RuleFor(x => x.Retry.MaxAttempts).GreaterThan(0);
        RuleFor(x => x.Retry.InitialInterval).GreaterThan(TimeSpan.Zero);
        RuleFor(x => x.Retry.BackoffCoefficient).GreaterThanOrEqualTo(1.0);
        RuleFor(x => x.Auth.TokenScope).NotEmpty()
            .When(x => x.Auth.Mode == OutboundAuthMode.AadClientCredentials)
            .WithMessage("Auth:TokenScope is required for AadClientCredentials auth.");
        RuleFor(x => x.Auth.ApiKeyValue).NotEmpty()
            .When(x => x.Auth.Mode == OutboundAuthMode.ApiKey);
        RuleFor(x => x.Auth.HmacSecret).NotEmpty()
            .When(x => x.Auth.Mode == OutboundAuthMode.Hmac);
    }
}
