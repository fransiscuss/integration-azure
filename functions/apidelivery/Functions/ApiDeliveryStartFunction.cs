using System.Text.Json;
using ApiDelivery.Orchestration;
using Integration.Abstractions;
using Microsoft.AspNetCore.Http;
using Microsoft.Azure.Functions.Worker;
using Microsoft.DurableTask;
using Microsoft.DurableTask.Client;
using Microsoft.Extensions.Logging;

namespace ApiDelivery.Functions;

/// <summary>HTTP entry point: POST a PipelineEnvelope to start a paged delivery. The
/// instance id is deterministic (<see cref="InstanceIdFactory"/>), so a repeated request for
/// the same file attaches to the existing orchestration instead of starting a second one —
/// the singleton idempotency pattern from the source repo, kept.</summary>
public sealed class ApiDeliveryStartFunction(ILogger<ApiDeliveryStartFunction> logger)
{
    [Function("ApiDeliveryStart")]
    public async Task<IResult> Run(
        [HttpTrigger(AuthorizationLevel.Function, "post", Route = "deliveries")] HttpRequest request,
        [DurableClient] DurableTaskClient client,
        CancellationToken ct)
    {
        PipelineEnvelope? envelope;
        try
        {
            envelope = await request.ReadFromJsonAsync<PipelineEnvelope>(ct);
        }
        catch (JsonException ex)
        {
            return Results.Problem(detail: ex.Message, statusCode: StatusCodes.Status400BadRequest, title: "InvalidEnvelope");
        }

        if (envelope is null)
        {
            return Results.Problem(detail: "request body is required", statusCode: StatusCodes.Status400BadRequest, title: "InvalidEnvelope");
        }

        var source = envelope.Output ?? envelope.Source;
        var instanceId = InstanceIdFactory.Create(
            envelope.Publisher, envelope.InterfaceName, source.Path.Split('/')[^1]);

        var existing = await client.GetInstanceAsync(instanceId, ct);
        if (existing is not null)
        {
            if (logger.IsEnabled(LogLevel.Information))
            {
                logger.LogInformation("delivery orchestration {InstanceId} already exists ({Status}); not starting a second one",
                    instanceId, existing.RuntimeStatus);
            }

            return Results.Accepted($"/runtime/webhooks/durabletask/instances/{instanceId}", new
            {
                instanceId,
                alreadyRunning = true,
                status = existing.RuntimeStatus.ToString(),
            });
        }

        await client.ScheduleNewOrchestrationInstanceAsync(
            "ApiDeliveryOrchestrator", envelope, new StartOrchestrationOptions { InstanceId = instanceId }, ct);

        return Results.Accepted($"/runtime/webhooks/durabletask/instances/{instanceId}", new
        {
            instanceId,
            alreadyRunning = false,
        });
    }
}
