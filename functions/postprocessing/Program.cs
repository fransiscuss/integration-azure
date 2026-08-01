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
using Microsoft.Extensions.Options;
using Postprocessing.Options;
using Postprocessing.Processing;

var builder = FunctionsApplication.CreateBuilder(args);
builder.ConfigureFunctionsWebApplication();

var configuration = builder.Configuration;
var credential = new DefaultAzureCredential();

var serviceBusNamespace = configuration["SERVICE_BUS_NAMESPACE__fullyQualifiedNamespace"]
    ?? throw new InvalidOperationException("SERVICE_BUS_NAMESPACE__fullyQualifiedNamespace is required");
var cosmosEndpoint = configuration["COSMOSDB_ENDPOINT"]
    ?? throw new InvalidOperationException("COSMOSDB_ENDPOINT is required");
var cosmosDatabase = configuration["COSMOSDB_DATABASE"] ?? "integration";
var ledgerContainer = configuration["COSMOSDB_LEDGER_CONTAINER"] ?? "ledger";

builder.Services.AddSingleton<TokenCredential>(credential);
builder.Services.AddConnectorOptions<PostprocessingOptions, PostprocessingOptionsValidator>(configuration, "Postprocessing");

builder.Services.AddSingleton(sp => new BlobServiceClient(
    new Uri(sp.GetRequiredService<IOptions<PostprocessingOptions>>().Value.OutputAccountEndpoint),
    credential));

builder.Services.AddSingleton(new ServiceBusClient(serviceBusNamespace, credential));
builder.Services.AddSingleton(new ServiceBusAdministrationClient(serviceBusNamespace, credential));
builder.Services.AddSingleton(sp => sp.GetRequiredService<ServiceBusClient>().CreateSender(
    sp.GetRequiredService<IOptions<PostprocessingOptions>>().Value.OutputQueue));

builder.Services.AddSingleton(new CosmosClient(cosmosEndpoint, credential));
builder.Services.AddPipelineLedger(cosmosDatabase, ledgerContainer);

builder.Services.AddSingleton<Integration.Connectors.Crypto.IPgpService, Integration.Connectors.Crypto.PgpCoreService>();
builder.Services.AddSingleton<Func<Uri, BlobClient>>(_ => uri => new BlobClient(uri, credential));
builder.Services.AddSingleton<PostprocessingProcessor>();

builder.Services.AddConnectorTelemetry("postprocessing");

builder.Services.AddSingleton<IHealthProbe>(sp => new ServiceBusHealthProbe(
    sp.GetRequiredService<ServiceBusAdministrationClient>(),
    sp.GetRequiredService<IOptions<PostprocessingOptions>>().Value.InputQueue));
builder.Services.AddSingleton<IHealthProbe>(sp => new CosmosHealthProbe(
    sp.GetRequiredService<CosmosClient>().GetContainer(cosmosDatabase, ledgerContainer)));
builder.Services.AddSingleton<IHealthProbe>(sp => new BlobStorageHealthProbe(
    sp.GetRequiredService<BlobServiceClient>().GetBlobContainerClient(
        sp.GetRequiredService<IOptions<PostprocessingOptions>>().Value.OutputContainer)));

builder.Build().Run();
