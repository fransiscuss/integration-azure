using Azure.Core;
using Azure.Identity;
using Azure.Messaging.ServiceBus;
using Azure.Messaging.ServiceBus.Administration;
using Azure.Storage.Blobs;
using Integration.Connectors.Http;
using Integration.Connectors.Http.Auth;
using Integration.Core;
using Integration.Core.Configuration;
using Integration.Core.Health;
using Integration.Core.Resilience;
using Microsoft.Azure.Cosmos;
using Microsoft.Azure.Functions.Worker.Builder;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Options;
using WebhookDelivery.Delivery;
using WebhookDelivery.Options;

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
builder.Services.AddConnectorOptions<WebhookDeliveryOptions, WebhookDeliveryOptionsValidator>(configuration, "WebhookDelivery");

builder.Services.AddSingleton(new ServiceBusClient(serviceBusNamespace, credential));
builder.Services.AddSingleton(new ServiceBusAdministrationClient(serviceBusNamespace, credential));
builder.Services.AddSingleton(new CosmosClient(cosmosEndpoint, credential));
builder.Services.AddPipelineLedger(cosmosDatabase, ledgerContainer);
builder.Services.AddSingleton<Func<Uri, BlobClient>>(_ => uri => new BlobClient(uri, credential));

builder.Services.AddSingleton(sp =>
{
    var auth = sp.GetRequiredService<IOptions<WebhookDeliveryOptions>>().Value.Auth;
    return new AuthenticatedApiClient(
        new HttpClient(),
        RequestAuthenticatorFactory.Create(auth, credential),
        ResiliencePipelines.OutboundHttp());
});
builder.Services.AddSingleton<IWebhookPoster, WebhookPoster>();
builder.Services.AddSingleton<WebhookDeliveryProcessor>();
builder.Services.AddConnectorTelemetry("webhookdelivery");

builder.Services.AddSingleton<IHealthProbe>(sp => new ServiceBusHealthProbe(
    sp.GetRequiredService<ServiceBusAdministrationClient>(),
    configuration["INPUT_QUEUE"] ?? throw new InvalidOperationException("INPUT_QUEUE is required")));
builder.Services.AddSingleton<IHealthProbe>(sp =>
    new CosmosHealthProbe(sp.GetRequiredService<CosmosClient>().GetContainer(cosmosDatabase, ledgerContainer)));

builder.Build().Run();
