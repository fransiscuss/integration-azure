using Azure.Core;
using Azure.Identity;
using Azure.Messaging.ServiceBus;
using Azure.Messaging.ServiceBus.Administration;
using Decompress.Options;
using Decompress.Processing;
using Integration.Connectors.Archive;
using Integration.Core;
using Integration.Core.Configuration;
using Integration.Core.Health;
using Microsoft.Azure.Functions.Worker.Builder;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;

var builder = FunctionsApplication.CreateBuilder(args);
builder.ConfigureFunctionsWebApplication();

var configuration = builder.Configuration;
var credential = new DefaultAzureCredential();

var serviceBusNamespace = configuration["SERVICE_BUS_NAMESPACE__fullyQualifiedNamespace"]
    ?? throw new InvalidOperationException("SERVICE_BUS_NAMESPACE__fullyQualifiedNamespace is required");
var inputQueue = configuration["INPUT_QUEUE"]
    ?? throw new InvalidOperationException("INPUT_QUEUE is required");
var outputQueue = configuration["Decompress:Output:Queue"]
    ?? throw new InvalidOperationException("Decompress:Output:Queue is required");

builder.Services.AddSingleton<TokenCredential>(credential);
builder.Services.AddSingleton(new ServiceBusClient(serviceBusNamespace, credential));
builder.Services.AddSingleton(sp => sp.GetRequiredService<ServiceBusClient>().CreateSender(outputQueue));
builder.Services.AddSingleton(new ServiceBusAdministrationClient(serviceBusNamespace, credential));

builder.Services.AddConnectorOptions<DecompressOptions, DecompressOptionsValidator>(configuration, "Decompress");

builder.Services.AddSingleton<IArchiveService, ZipArchiveService>();
builder.Services.AddSingleton<IBlobStore, AzureBlobStore>();
builder.Services.AddSingleton<DecompressProcessor>();

builder.Services.AddConnectorTelemetry("decompress");

builder.Services.AddSingleton<IHealthProbe>(sp =>
    new ServiceBusHealthProbe(sp.GetRequiredService<ServiceBusAdministrationClient>(), inputQueue));

builder.Build().Run();
