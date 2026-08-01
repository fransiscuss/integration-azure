using System.Diagnostics;
using System.Text.RegularExpressions;
using Azure.Storage.Blobs;
using Integration.Abstractions.Expressions;
using Integration.Connectors.Sftp;
using Integration.Core.Telemetry;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using Publish.Options;

namespace Publish.Polling;

public interface IPublishPoller
{
    /// <returns>The number of files fully published (all destinations + archive/delete).</returns>
    public Task<int> RunAsync(CancellationToken ct);
}

/// <summary>One timer tick: list the remote in-directory, stream each match to every
/// configured blob destination, then archive or delete the remote file. A failed file is
/// left in place for the next poll and never blocks the rest of the batch.</summary>
public sealed partial class PublishPoller(
    ISftpClient sftp,
    BlobServiceClient blobs,
    IExpressionEvaluator evaluator,
    IOptions<PublishOptions> options,
    ConnectorTelemetry telemetry,
    ILogger<PublishPoller> logger) : IPublishPoller
{
    public async Task<int> RunAsync(CancellationToken ct)
    {
        var opts = options.Value;
        var pattern = PublishFileMatcher.Compile(opts.FilePattern);

        IReadOnlyList<SftpFileInfo> files;
        try
        {
            files = await sftp.ListAsync(opts.InDirectory, pattern, opts.MinAge, ct);
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            // transient listing failure — the next timer tick retries; there is no message to dead-letter
            LogPollFailed(ex, opts.InDirectory);
            return 0;
        }

        var published = 0;
        foreach (var file in files)
        {
            using var activity = telemetry.StartActivity("publish.file", opts.Publisher, opts.InterfaceName, file.Name);
            try
            {
                await PublishFileAsync(file, pattern, opts, ct);
                activity?.SetTag("publish.outcome", "published");
                published++;
            }
            catch (Exception ex) when (ex is not OperationCanceledException)
            {
                activity?.SetTag("publish.outcome", "failed");
                LogFileFailed(ex, file.FullPath);
            }
        }

        telemetry.MessagesProcessed.Add(published);
        return published;
    }

    private async Task PublishFileAsync(SftpFileInfo file, Regex pattern, PublishOptions opts, CancellationToken ct)
    {
        var context = new ExpressionContext
        {
            Route = PublishFileMatcher.ExtractTokens(pattern, file.Name),
            TraceId = Activity.Current?.TraceId.ToString() ?? Guid.NewGuid().ToString(),
            RequestId = Guid.NewGuid().ToString(),
            Now = DateTimeOffset.UtcNow,
        };

        // one fresh read stream per destination: no whole-file buffering, and a mid-fan-out
        // failure only re-downloads what a retry actually needs
        foreach (var destination in opts.Destinations)
        {
            var fileName = evaluator.EvaluateTemplate(destination.FileNameTemplate, context);
            var blobPath = string.IsNullOrEmpty(destination.PathPrefix)
                ? fileName
                : $"{destination.PathPrefix.TrimEnd('/')}/{fileName}";
            var blob = blobs.GetBlobContainerClient(destination.Container).GetBlobClient(blobPath);
            await using var stream = await sftp.OpenReadAsync(file.FullPath, ct);
            await blob.UploadAsync(stream, overwrite: true, ct);
        }

        switch (opts.OnSuccess)
        {
            case "archive":
                var archiveDirectory = opts.ArchiveDirectory
                    ?? throw new InvalidOperationException("archiveDirectory is required when onSuccess is 'archive'");
                await sftp.EnsureDirectoryAsync(archiveDirectory, ct);
                await sftp.RenameAsync(file.FullPath, $"{archiveDirectory.TrimEnd('/')}/{file.Name}", ct);
                break;
            case "delete":
                await sftp.DeleteAsync(file.FullPath, ct);
                break;
        }
    }

    [LoggerMessage(Level = LogLevel.Error, Message = "Poll of {directory} failed; leaving files for the next run")]
    private partial void LogPollFailed(Exception exception, string directory);

    [LoggerMessage(Level = LogLevel.Error, Message = "Failed to publish {file}; leaving it in place for a later poll")]
    private partial void LogFileFailed(Exception exception, string file);
}
