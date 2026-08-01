using Azure.Core;
using Azure.Identity;
using Azure.Messaging.ServiceBus;
using Integration.Core;
using Integration.Core.Configuration;
using Integration.Transform;
using Microsoft.Azure.Functions.Worker;
using Microsoft.Azure.Functions.Worker.Builder;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Transformation.Config;
using Transformation.Options;
using Transformation.Processing;

var builder = FunctionsApplication.CreateBuilder(args);
builder.ConfigureFunctionsWebApplication();

var configuration = builder.Configuration;
var credential = new DefaultAzureCredential();

builder.Services.AddSingleton<TokenCredential>(credential);

builder.Services.AddConnectorOptions<TransformationOptions, TransformationOptionsValidator>(configuration, "Transformation");
builder.Services.AddExpressionEvaluator();
builder.Services.AddConnectorTelemetry("transformation");

builder.Services.AddSingleton(new ServiceBusClient(
    configuration["SERVICE_BUS_NAMESPACE__fullyQualifiedNamespace"] ?? throw new InvalidOperationException("SERVICE_BUS_NAMESPACE__fullyQualifiedNamespace is required"),
    credential));

builder.Services.AddSingleton<IInstanceConfigLoader>(new BlobInstanceConfigLoader(credential));
builder.Services.AddSingleton<IPayloadStore>(new BlobPayloadStore(credential));
builder.Services.AddSingleton<EnvelopeTemplateRenderer>();
builder.Services.AddSingleton<TransformationProcessor>();

builder.Services.AddSingleton<ITransformer, CsvToJsonTransformer>();
builder.Services.AddSingleton<ITransformer, JsonToJsonTransformer>();
builder.Services.AddSingleton<ITransformer, XsltTransformer>();
builder.Services.AddSingleton<ITransformer>(new HttpTransformer(new HttpClient()));
builder.Services.AddSingleton<TransformerRegistry>();

// No IHealthProbe registrations: every resource this connector touches (config blobs,
// input/output containers, output queues) is per-integration config, and probing the input
// queue would require Manage rights the identity deliberately doesn't have.

builder.Build().Run();
