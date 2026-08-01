using Azure.Core;
using Azure.Identity;
using Azure.Messaging.ServiceBus;
using Azure.Messaging.ServiceBus.Administration;
using Azure.Storage.Blobs;
using Integration.Connectors.Crypto;
using Integration.Core;
using Integration.Core.Configuration;
using Integration.Core.Health;
using Microsoft.Azure.Functions.Worker.Builder;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Preprocessing.Options;

var builder = FunctionsApplication.CreateBuilder(args);
builder.ConfigureFunctionsWebApplication();

var configuration = builder.Configuration;
var credential = new DefaultAzureCredential();

var serviceBusNamespace = configuration["SERVICE_BUS_NAMESPACE__fullyQualifiedNamespace"]
    ?? throw new InvalidOperationException("SERVICE_BUS_NAMESPACE__fullyQualifiedNamespace is required");
var payloadStorageEndpoint = configuration["PAYLOAD_STORAGE_ACCOUNT_ENDPOINT"]
    ?? throw new InvalidOperationException("PAYLOAD_STORAGE_ACCOUNT_ENDPOINT is required");
var inputQueue = configuration["Preprocessing:InputQueue"]
    ?? throw new InvalidOperationException("Preprocessing:InputQueue is required");
var outputContainer = configuration["Preprocessing:OutputContainer"] ?? "cleartext";

builder.Services.AddSingleton<TokenCredential>(credential);
builder.Services.AddSingleton(new ServiceBusClient(serviceBusNamespace, credential));
builder.Services.AddSingleton(new ServiceBusAdministrationClient(serviceBusNamespace, credential));
builder.Services.AddSingleton(new BlobServiceClient(new Uri(payloadStorageEndpoint), credential));

builder.Services.AddConnectorOptions<PreprocessingOptions, PreprocessingOptionsValidator>(configuration, "Preprocessing");
builder.Services.AddSingleton<IPgpService, PgpCoreService>();
builder.Services.AddSingleton<PreprocessingConfigResolver>();
builder.Services.AddConnectorTelemetry("preprocessing");

builder.Services.AddSingleton<IHealthProbe>(sp =>
    new ServiceBusHealthProbe(sp.GetRequiredService<ServiceBusAdministrationClient>(), inputQueue));
builder.Services.AddSingleton<IHealthProbe>(sp =>
    new BlobStorageHealthProbe(sp.GetRequiredService<BlobServiceClient>().GetBlobContainerClient(outputContainer)));

builder.Build().Run();
