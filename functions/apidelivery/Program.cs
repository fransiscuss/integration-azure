using ApiDelivery.Options;
using ApiDelivery.Orchestration;
using Azure.Core;
using Azure.Identity;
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

var builder = FunctionsApplication.CreateBuilder(args);
builder.ConfigureFunctionsWebApplication();

var configuration = builder.Configuration;
var credential = new DefaultAzureCredential();

var cosmosEndpoint = configuration["COSMOSDB_ENDPOINT"]
    ?? throw new InvalidOperationException("COSMOSDB_ENDPOINT is required");
var cosmosDatabase = configuration["COSMOSDB_DATABASE"] ?? "integration";
var ledgerContainer = configuration["COSMOSDB_LEDGER_CONTAINER"] ?? "pipeline";

builder.Services.AddSingleton<TokenCredential>(credential);
builder.Services.AddConnectorOptions<ApiDeliveryOptions, ApiDeliveryOptionsValidator>(configuration, "ApiDelivery");

builder.Services.AddSingleton(new CosmosClient(cosmosEndpoint, credential));
builder.Services.AddPipelineLedger(cosmosDatabase, ledgerContainer);
builder.Services.AddSingleton<Func<Uri, BlobClient>>(_ => uri => new BlobClient(uri, credential));

builder.Services.AddSingleton(sp =>
{
    var auth = sp.GetRequiredService<IOptions<ApiDeliveryOptions>>().Value.Auth;
    return new AuthenticatedApiClient(
        new HttpClient(),
        RequestAuthenticatorFactory.Create(auth, credential),
        ResiliencePipelines.OutboundHttp());
});
builder.Services.AddSingleton<ApiDeliveryActivities>();
builder.Services.AddConnectorTelemetry("apidelivery");

builder.Services.AddSingleton<IHealthProbe>(sp =>
    new CosmosHealthProbe(sp.GetRequiredService<CosmosClient>().GetContainer(cosmosDatabase, ledgerContainer)));

builder.Build().Run();
