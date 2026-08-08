using ApiDelivery.Options;
using ApiDelivery.Orchestration;
using Integration.Abstractions;
using Microsoft.Azure.Functions.Worker;
using Microsoft.DurableTask;
using Microsoft.Extensions.Options;

namespace ApiDelivery.Functions;

/// <summary>The paged delivery orchestration: mark InProgress → count records → POST each
/// page in order → mark Delivered (or Failed with the offending status). All I/O is in the
/// activities; the retry policy comes from config, not hard-coded constants.</summary>
public sealed class ApiDeliveryOrchestrator(IOptions<ApiDeliveryOptions> options)
{
    [Function("ApiDeliveryOrchestrator")]
    public async Task Run([OrchestrationTrigger] TaskOrchestrationContext context)
    {
        var envelope = context.GetInput<PipelineEnvelope>()
            ?? throw new InvalidOperationException("orchestration input must be a PipelineEnvelope");

        var retry = options.Value.Retry;
        var taskOptions = new TaskOptions(new RetryPolicy(
            retry.MaxAttempts, retry.InitialInterval, retry.BackoffCoefficient));

        await context.CallActivityAsync(
            "ApiDelivery_UpdateStatus",
            new UpdateStatusInput(envelope, Integration.Abstractions.LedgerStatus.DeliveryInProgress),
            taskOptions);

        var count = await context.CallActivityAsync<int>("ApiDelivery_GetRecordCount", envelope, taskOptions);
        var pages = PageCalculator.PageCount(count, options.Value.PageSize);
        context.SetCustomStatus(new { totalRecords = count, totalPages = pages });

        for (var page = 0; page < pages; page++)
        {
            var result = await context.CallActivityAsync<PostPageResult>(
                "ApiDelivery_PostPage", new PostPageInput(envelope, page), taskOptions);

            if (StatusClassifier.IsSuccess(result.StatusCode, options.Value.SuccessStatusCodes))
            {
                continue;
            }

            await context.CallActivityAsync(
                "ApiDelivery_UpdateStatus",
                new UpdateStatusInput(envelope, Integration.Abstractions.LedgerStatus.Failed,
                    $"page {result.Page} returned {result.StatusCode}"),
                taskOptions);
            context.SetCustomStatus(new { failed = true, page = result.Page, statusCode = result.StatusCode });
            return;
        }

        await context.CallActivityAsync(
            "ApiDelivery_UpdateStatus",
            new UpdateStatusInput(envelope, Integration.Abstractions.LedgerStatus.Delivered),
            taskOptions);
        context.SetCustomStatus(new { delivered = true, totalRecords = count });
    }
}
