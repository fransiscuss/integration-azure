using Azure.Core;
using Azure.Identity;
using Microsoft.Extensions.Configuration;

namespace Integration.Core.Configuration;

/// <summary>Configuration source for a connector-instance config file hosted in blob
/// storage. Replaces the source repo's <c>node-cache</c> with a 2-hour TTL and no
/// invalidation path: this polls the blob's ETag on <see cref="PollInterval"/> and only
/// re-downloads and re-parses when it changes, then raises a reload token so
/// <c>IOptionsMonitor&lt;T&gt;</c> observers pick it up without a restart.</summary>
public sealed class BlobConfigurationSource : IConfigurationSource
{
    public required Uri BlobUri { get; init; }

    public TokenCredential Credential { get; init; } = new DefaultAzureCredential();

    public TimeSpan PollInterval { get; init; } = TimeSpan.FromMinutes(5);

    /// <summary>Section prefix under which the blob's keys are mounted, e.g. "Integration" so
    /// a top-level <c>sftp.host</c> in the blob becomes <c>Integration:sftp:host</c>.</summary>
    public string? SectionPrefix { get; init; }

    public IConfigurationProvider Build(IConfigurationBuilder builder) => new BlobConfigurationProvider(this);
}
