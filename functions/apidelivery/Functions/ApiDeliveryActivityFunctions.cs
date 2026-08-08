using ApiDelivery.Orchestration;
using Integration.Abstractions;
using Microsoft.Azure.Functions.Worker;
using Microsoft.DurableTask;

namespace ApiDelivery.Functions;

/// <summary>Thin activity wrappers over <see cref="ApiDeliveryActivities"/> — the class
/// holds the dependencies, the functions are the Durable Task surface.</summary>
public sealed class ApiDeliveryActivityFunctions(ApiDeliveryActivities activities)
{
    [Function("ApiDelivery_GetRecordCount")]
    public Task<int> GetRecordCount([ActivityTrigger] PipelineEnvelope envelope, CancellationToken ct) =>
        activities.GetRecordCountAsync(envelope, ct);

    [Function("ApiDelivery_PostPage")]
    public Task<PostPageResult> PostPage([ActivityTrigger] PostPageInput input, CancellationToken ct) =>
        activities.PostPageAsync(input, ct);

    [Function("ApiDelivery_UpdateStatus")]
    public Task UpdateStatus([ActivityTrigger] UpdateStatusInput input, CancellationToken ct) =>
        activities.UpdateStatusAsync(input, ct);
}
