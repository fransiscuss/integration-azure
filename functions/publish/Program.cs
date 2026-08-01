using Azure.Core;
using Azure.Identity;
using Azure.Storage.Blobs;
using Integration.Connectors.Sftp;
using Integration.Core;
using Integration.Core.Concurrency;
using Integration.Core.Configuration;
using Integration.Core.Health;
using Microsoft.Azure.Functions.Worker.Builder;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Options;
using Publish.Options;
using Publish.Polling;

var builder = FunctionsApplication.CreateBuilder(args);
builder.ConfigureFunctionsWebApplication();

var configuration = builder.Configuration;
var credential = new DefaultAzureCredential();

var storageEndpoint = configuration["STORAGE_ACCOUNT_ENDPOINT"]
    ?? throw new InvalidOperationException("STORAGE_ACCOUNT_ENDPOINT is required");
var lockContainerName = configuration["LOCK_CONTAINER"] ?? "publish-locks";

builder.Services.AddConnectorOptions<PublishOptions, PublishOptionsValidator>(configuration, "Publish");

builder.Services.AddSingleton<TokenCredential>(credential);
builder.Services.AddSingleton(new BlobServiceClient(new Uri(storageEndpoint), credential));

builder.Services.AddExpressionEvaluator();
builder.Services.AddConnectorTelemetry("publish");

// one SFTP session per poll — SshNetSftpClient connects lazily and disposes with the invocation
builder.Services.AddTransient<ISftpClient>(sp =>
{
    var sftp = sp.GetRequiredService<IOptions<PublishOptions>>().Value.Sftp;
    return new SshNetSftpClient(new SftpCredentials
    {
        Host = sftp.Host,
        Port = sftp.Port,
        Username = sftp.Username,
        Password = sftp.Password,
        PrivateKey = sftp.PrivateKey,
        Passphrase = sftp.Passphrase,
    });
});

builder.Services.AddTransient<IPublishPoller, PublishPoller>();

builder.Services.AddSingleton(sp => new BlobLeaseLock(
    sp.GetRequiredService<BlobServiceClient>().GetBlobContainerClient(lockContainerName), "publish.poll.lock"));
builder.Services.AddSingleton<IPollLock>(sp =>
    new BlobLeasePollLock(sp.GetRequiredService<BlobLeaseLock>(), TimeSpan.FromMinutes(15)));

builder.Services.AddSingleton<IHealthProbe>(sp =>
    new BlobStorageHealthProbe(sp.GetRequiredService<BlobServiceClient>().GetBlobContainerClient(lockContainerName)));

builder.Build().Run();
