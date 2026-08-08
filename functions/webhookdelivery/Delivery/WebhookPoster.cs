using System.Text.Json.Nodes;
using Integration.Connectors.Http;
using Microsoft.Extensions.Options;
using WebhookDelivery.Options;

namespace WebhookDelivery.Delivery;

/// <summary><see cref="IWebhookPoster"/> over the shared authenticated HTTP client. The
/// resilience pipeline lives inside <c>AuthenticatedApiClient</c>; what reaches this caller
/// has already survived the configured retries.</summary>
public sealed class WebhookPoster(AuthenticatedApiClient client, IOptions<WebhookDeliveryOptions> options) : IWebhookPoster
{
    public async Task<int> PostAsync(JsonNode payload, CancellationToken ct)
    {
        var opts = options.Value;
        var response = await client.PostJsonAsync(new Uri(opts.Endpoint), payload, opts.Headers, ct);
        return (int)response.StatusCode;
    }
}
