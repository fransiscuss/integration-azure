using Integration.Abstractions;
using Integration.Abstractions.Expressions;
using Integration.Core.Expressions;
using Integration.Core.Ledger;
using Integration.Core.Telemetry;
using Microsoft.Azure.Cosmos;
using Microsoft.Extensions.DependencyInjection;

namespace Integration.Core;

public static class ServiceCollectionExtensions
{
    public static IServiceCollection AddPipelineLedger(
        this IServiceCollection services, string databaseId, string containerId)
    {
        services.AddSingleton<IPipelineLedger>(sp =>
        {
            var client = sp.GetRequiredService<CosmosClient>();
            return new CosmosPipelineLedger(client.GetContainer(databaseId, containerId));
        });

        return services;
    }

    public static IServiceCollection AddConnectorTelemetry(this IServiceCollection services, string connectorName)
    {
        services.AddSingleton(new ConnectorTelemetry(connectorName));
        return services;
    }

    public static IServiceCollection AddExpressionEvaluator(this IServiceCollection services)
    {
        services.AddSingleton<IExpressionEvaluator, ExpressionEvaluator>();
        return services;
    }
}
