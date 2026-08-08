using Azure.Core;
using Azure.Identity;
using Azure.Messaging.ServiceBus;
using Azure.Messaging.ServiceBus.Administration;
using Integration.Core;
using Integration.Core.Configuration;
using Integration.Core.Health;
using Microsoft.Azure.Cosmos;
using Microsoft.Azure.Functions.Worker.Builder;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Sequence.Gate;
using Sequence.Options;

var builder = FunctionsApplication.CreateBuilder(args);
builder.ConfigureFunctionsWebApplication();

var configuration = builder.Configuration;
var credential = new DefaultAzureCredential();

var serviceBusNamespace = configuration["SERVICE_BUS_NAMESPACE__fullyQualifiedNamespace"]
    ?? throw new InvalidOperationException("SERVICE_BUS_NAMESPACE__fullyQualifiedNamespace is required");
var cosmosEndpoint = configuration["COSMOSDB_ENDPOINT"]
    ?? throw new InvalidOperationException("COSMOSDB_ENDPOINT is required");
var cosmosDatabase = configuration["COSMOSDB_DATABASE"] ?? "integration";
var ledgerContainer = configuration["COSMOSDB_LEDGER_CONTAINER"] ?? "pipeline";

builder.Services.AddSingleton<TokenCredential>(credential);
builder.Services.AddConnectorOptions<SequenceOptions, SequenceOptionsValidator>(configuration, "Sequence");

builder.Services.AddSingleton(new ServiceBusClient(serviceBusNamespace, credential));
builder.Services.AddSingleton(new ServiceBusAdministrationClient(serviceBusNamespace, credential));
builder.Services.AddSingleton(new CosmosClient(cosmosEndpoint, credential));
builder.Services.AddPipelineLedger(cosmosDatabase, ledgerContainer);

builder.Services.AddSingleton<SequenceGate>();
builder.Services.AddConnectorTelemetry("sequence");

builder.Services.AddSingleton<IHealthProbe>(sp => new ServiceBusHealthProbe(
    sp.GetRequiredService<ServiceBusAdministrationClient>(),
    configuration["INPUT_QUEUE"] ?? throw new InvalidOperationException("INPUT_QUEUE is required")));
builder.Services.AddSingleton<IHealthProbe>(sp =>
    new CosmosHealthProbe(sp.GetRequiredService<CosmosClient>().GetContainer(cosmosDatabase, ledgerContainer)));

builder.Build().Run();
