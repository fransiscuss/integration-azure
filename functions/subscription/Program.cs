using Azure.Core;
using Azure.Identity;
using Azure.Messaging.ServiceBus;
using Azure.Messaging.ServiceBus.Administration;
using Azure.Storage.Blobs;
using Integration.Core;
using Integration.Core.Configuration;
using Integration.Core.Health;
using Microsoft.Azure.Cosmos;
using Microsoft.Azure.Functions.Worker.Builder;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Subscription.Messaging;
using Subscription.Options;
using Subscription.Routing;

var builder = FunctionsApplication.CreateBuilder(args);
builder.ConfigureFunctionsWebApplication();

var configuration = builder.Configuration;
var credential = new DefaultAzureCredential();

var configContainer = configuration["CONFIG_CONTAINER"] ?? "subscription-config";
var configBlobName = configuration["CONFIG_NAME"] ?? "subscription.yaml";
var cosmosDatabase = configuration["COSMOSDB_DATABASE"] ?? "integration";
var ledgerContainerName = configuration["LEDGER_CONTAINER"] ?? "pipeline";
var inputQueueName = configuration["INPUT_QUEUE_NAME"] ?? throw new InvalidOperationException("INPUT_QUEUE_NAME is required");
var serviceBusNamespace = configuration["SERVICE_BUS_NAMESPACE__fullyQualifiedNamespace"] ?? throw new InvalidOperationException("SERVICE_BUS_NAMESPACE__fullyQualifiedNamespace is required");

var configStorageEndpoint = configuration["CONFIG_STORAGE_ACCOUNT_ENDPOINT"] ?? throw new InvalidOperationException("CONFIG_STORAGE_ACCOUNT_ENDPOINT is required");

// The routing table (subject pattern, routes, subscriber instance configs) is layer-4
// config: blob-hosted and hot-reloaded. Mounted before options binding so ValidateOnStart
// fails the host at boot on an invalid table, not on the first message.
builder.Configuration.AddBlobConfig(
    new Uri($"{configStorageEndpoint.TrimEnd('/')}/{configContainer}/{configBlobName}"),
    credential,
    sectionPrefix: "Subscription");

builder.Services.AddSingleton<TokenCredential>(credential);

builder.Services.AddSingleton(new BlobServiceClient(new Uri(configStorageEndpoint), credential));

builder.Services.AddConnectorOptions<SubscriptionOptions, SubscriptionOptionsValidator>(configuration, "Subscription");

builder.Services.AddSingleton(new ServiceBusClient(serviceBusNamespace, credential));

builder.Services.AddSingleton(sp => new CosmosClient(
    configuration["COSMOSDB_ENDPOINT"] ?? throw new InvalidOperationException("COSMOSDB_ENDPOINT is required"),
    credential));

builder.Services.AddPipelineLedger(cosmosDatabase, ledgerContainerName);

builder.Services.AddSingleton<IEnvelopeDispatcher, ServiceBusEnvelopeDispatcher>();
builder.Services.AddSingleton<SubscriptionRouter>();

builder.Services.AddConnectorTelemetry("subscription");

builder.Services.AddSingleton<IHealthProbe>(sp =>
    new BlobStorageHealthProbe(sp.GetRequiredService<BlobServiceClient>().GetBlobContainerClient(configContainer)));
builder.Services.AddSingleton<IHealthProbe>(sp =>
    new CosmosHealthProbe(sp.GetRequiredService<CosmosClient>().GetContainer(cosmosDatabase, ledgerContainerName)));
builder.Services.AddSingleton<IHealthProbe>(_ =>
    new ServiceBusHealthProbe(new ServiceBusAdministrationClient(serviceBusNamespace, credential), inputQueueName));

builder.Build().Run();
