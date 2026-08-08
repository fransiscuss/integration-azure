using FluentValidation;
using Integration.Connectors.Http.Auth;

namespace WebhookDelivery.Options;

public sealed record WebhookDeliveryOptions
{
    /// <summary>Webhook URL. A Key Vault reference in deployed environments when the URL
    /// itself is a secret (as it is for chat webhooks).</summary>
    public required string Endpoint { get; init; }

    public OutboundAuthOptions Auth { get; init; } = new();

    /// <summary>Extra headers sent verbatim on every POST.</summary>
    public IReadOnlyDictionary<string, string> Headers { get; init; } = new Dictionary<string, string>();

    /// <summary>Status codes treated as delivered. 429/5xx not listed here are retried
    /// (abandon); any other non-listed code is terminal (dead-letter).</summary>
    public int[] SuccessStatusCodes { get; init; } = [200, 201, 202, 204];

    /// <summary>Parts per POST. 1 = each array element is posted individually, in order;
    /// N = the array is chunked into arrays of N and each chunk is one POST.</summary>
    public int BatchSize { get; init; } = 1;

    /// <summary>When set, each part is posted as <c>{ "&lt;name&gt;": "&lt;part as text&gt;" }</c>
    /// — the shape chat webhooks expect — instead of posting the part itself.</summary>
    public string? WrapProperty { get; init; }
}

public sealed class WebhookDeliveryOptionsValidator : AbstractValidator<WebhookDeliveryOptions>
{
    public WebhookDeliveryOptionsValidator()
    {
        RuleFor(x => x.Endpoint).NotEmpty();
        RuleFor(x => x.SuccessStatusCodes).NotEmpty();
        RuleFor(x => x.BatchSize).GreaterThan(0);
        RuleFor(x => x.Auth.TokenScope).NotEmpty()
            .When(x => x.Auth.Mode == OutboundAuthMode.AadClientCredentials)
            .WithMessage("Auth:TokenScope is required for AadClientCredentials auth.");
        RuleFor(x => x.Auth.ApiKeyValue).NotEmpty()
            .When(x => x.Auth.Mode == OutboundAuthMode.ApiKey);
        RuleFor(x => x.Auth.HmacSecret).NotEmpty()
            .When(x => x.Auth.Mode == OutboundAuthMode.Hmac);
    }
}
