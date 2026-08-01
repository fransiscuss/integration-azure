using Azure.Core;
using Azure.Identity;
using Azure.Messaging.ServiceBus;
using Azure.Storage.Blobs;
using Facade.Auth;
using Facade.Idempotency;
using Facade.Mapping;
using Facade.Options;
using Facade.Routing;
using Facade.Sinks;
using Facade.Validation;
using Integration.Core;
using Integration.Core.Health;
using Integration.Core.Resilience;
using Microsoft.Azure.Cosmos;
using Microsoft.Azure.Functions.Worker;
using Microsoft.Azure.Functions.Worker.Builder;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Options;

var builder = FunctionsApplication.CreateBuilder(args);
builder.ConfigureFunctionsWebApplication();

var configuration = builder.Configuration;
var credential = new DefaultAzureCredential();

var configContainer = configuration["CONFIG_CONTAINER"] ?? "facade-config";
var configBlobName = configuration["CONFIG_NAME"] ?? "routes.yaml";
var cosmosDatabase = configuration["COSMOSDB_DATABASE"] ?? "integration";
var idempotencyContainerName = configuration["COSMOSDB_IDEMPOTENCY_CONTAINER"] ?? "idempotency";

builder.Services.AddSingleton<TokenCredential>(credential);

builder.Services.AddSingleton(new BlobServiceClient(
    new Uri(configuration["CONFIG_STORAGE_ACCOUNT_ENDPOINT"] ?? throw new InvalidOperationException("CONFIG_STORAGE_ACCOUNT_ENDPOINT is required")),
    credential));

builder.Services.AddSingleton<FacadeConfigLoader>();
builder.Services.AddSingleton<IOptionsMonitor<FacadeOptions>>(sp => new FacadeOptionsMonitor(
    sp.GetRequiredService<FacadeConfigLoader>(), configContainer, configBlobName, TimeSpan.FromMinutes(5)));

builder.Services.AddSingleton<RouteMatcher>();
builder.Services.AddSingleton<RouteAuthenticator>();
builder.Services.AddSingleton(sp => new SchemaRegistry(sp.GetRequiredService<BlobServiceClient>(), configContainer));
builder.Services.AddExpressionEvaluator();
builder.Services.AddSingleton<CloudEventMapper>();

builder.Services.AddSingleton(sp => new ServiceBusClient(
    configuration["SERVICE_BUS_NAMESPACE__fullyQualifiedNamespace"] ?? throw new InvalidOperationException("SERVICE_BUS_NAMESPACE__fullyQualifiedNamespace is required"),
    credential));

builder.Services.AddSingleton(ResiliencePipelines.OutboundHttp());
builder.Services.AddSingleton<FacadeSinkPublisher>();

builder.Services.AddSingleton(sp => new CosmosClient(
    configuration["COSMOSDB_ENDPOINT"] ?? throw new InvalidOperationException("COSMOSDB_ENDPOINT is required"),
    credential));

builder.Services.AddSingleton(sp => new IdempotencyStore(
    sp.GetRequiredService<CosmosClient>().GetContainer(cosmosDatabase, idempotencyContainerName)));

builder.Services.AddConnectorTelemetry("facade");

builder.Services.AddSingleton<IHealthProbe>(sp =>
    new BlobStorageHealthProbe(sp.GetRequiredService<BlobServiceClient>().GetBlobContainerClient(configContainer)));
builder.Services.AddSingleton<IHealthProbe>(sp =>
    new CosmosHealthProbe(sp.GetRequiredService<CosmosClient>().GetContainer(cosmosDatabase, idempotencyContainerName)));

builder.Build().Run();
