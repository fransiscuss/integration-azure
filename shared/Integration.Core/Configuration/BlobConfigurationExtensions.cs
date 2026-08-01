using Azure.Core;
using Microsoft.Extensions.Configuration;

namespace Integration.Core.Configuration;

public static class BlobConfigurationExtensions
{
    /// <summary>Mounts a connector-instance config blob into the configuration tree. Call
    /// this after environment variables so app settings can still override a config value
    /// for a one-off diagnostic without editing the blob.</summary>
    public static IConfigurationBuilder AddBlobConfig(
        this IConfigurationBuilder builder,
        Uri blobUri,
        TokenCredential credential,
        string? sectionPrefix = null,
        TimeSpan? pollInterval = null)
    {
        return builder.Add(new BlobConfigurationSource
        {
            BlobUri = blobUri,
            Credential = credential,
            SectionPrefix = sectionPrefix,
            PollInterval = pollInterval ?? TimeSpan.FromMinutes(5),
        });
    }
}
