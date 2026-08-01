namespace Integration.Transform;

/// <summary>Delegates to an external transformation engine over HTTP — the escape hatch for
/// reusing the source repo's private <c>@zenergy/transformation-artifact</c> engine (or any
/// equivalent) as a sidecar during migration, instead of porting every interface's mapping
/// logic on day one. Endpoint and headers come from <see cref="TransformContext.Properties"/>.</summary>
public sealed class HttpTransformer(HttpClient httpClient) : ITransformer
{
    public string Name => "Http";

    public async Task TransformAsync(Stream input, Stream output, TransformContext context, CancellationToken ct)
    {
        if (!context.Properties.TryGetValue("endpoint", out var endpoint))
        {
            throw new InvalidOperationException("Http transformer requires 'endpoint' in transform settings");
        }

        using var request = new HttpRequestMessage(HttpMethod.Post, endpoint)
        {
            Content = new StreamContent(input),
        };

        foreach (var (key, value) in context.Properties.Where(p => p.Key.StartsWith("header.", StringComparison.Ordinal)))
        {
            request.Headers.TryAddWithoutValidation(key["header.".Length..], value);
        }

        using var response = await httpClient.SendAsync(request, HttpCompletionOption.ResponseHeadersRead, ct);
        response.EnsureSuccessStatusCode();
        await using var responseStream = await response.Content.ReadAsStreamAsync(ct);
        await responseStream.CopyToAsync(output, ct);
    }
}
