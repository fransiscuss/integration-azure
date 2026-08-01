using Azure.Core;
using Azure.Identity;
using Azure.Messaging.ServiceBus;
using Compress.Options;
using Integration.Core;
using Integration.Core.Configuration;
using Integration.Connectors.Archive;
using Microsoft.Azure.Functions.Worker.Builder;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;

var builder = FunctionsApplication.CreateBuilder(args);
builder.ConfigureFunctionsWebApplication();

var credential = new DefaultAzureCredential();
builder.Services.AddSingleton<TokenCredential>(credential);

builder.Services.AddConnectorOptions<CompressOptions, CompressOptionsValidator>(builder.Configuration, "Compress");

builder.Services.AddSingleton<IArchiveService, ZipArchiveService>();

builder.Services.AddSingleton(new ServiceBusClient(
    builder.Configuration["SERVICE_BUS_NAMESPACE__fullyQualifiedNamespace"] ?? throw new InvalidOperationException("SERVICE_BUS_NAMESPACE__fullyQualifiedNamespace is required"),
    credential));

builder.Services.AddConnectorTelemetry("compress");

builder.Build().Run();
