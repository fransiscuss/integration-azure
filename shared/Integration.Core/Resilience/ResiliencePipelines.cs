using Polly;
using Polly.CircuitBreaker;
using Polly.Retry;
using Polly.Timeout;

namespace Integration.Core.Resilience;

/// <summary>Shared Polly v8 pipelines for outbound calls (SFTP, HTTP sinks, Cosmos).
/// Replaces the source repo's blocking, lock-holding <c>retryDelay()</c> — these pipelines
/// never sleep while a Service Bus lock is held; the caller decides whether to abandon and
/// let the host redeliver, or schedule a delayed retry, once the pipeline gives up.</summary>
public static class ResiliencePipelines
{
    /// <summary>Exponential backoff with jitter for a transient dependency call. Does not
    /// retry indefinitely — callers combine this with the connector's own
    /// <c>maxDeliveryCount</c> policy for overall retry budget.</summary>
    public static ResiliencePipeline Transient(int maxRetryAttempts = 3, TimeSpan? baseDelay = null) =>
        new ResiliencePipelineBuilder()
            .AddRetry(new RetryStrategyOptions
            {
                ShouldHandle = new PredicateBuilder().Handle<Exception>(IsTransient),
                MaxRetryAttempts = maxRetryAttempts,
                BackoffType = DelayBackoffType.Exponential,
                UseJitter = true,
                Delay = baseDelay ?? TimeSpan.FromSeconds(1),
            })
            .AddTimeout(TimeSpan.FromMinutes(2))
            .Build();

    /// <summary>Adds a circuit breaker on top of <see cref="Transient"/> for outbound HTTP
    /// sinks (facade publish, webhook/API delivery) so a downstream outage fails fast
    /// instead of queuing retries behind a dead endpoint.</summary>
    public static ResiliencePipeline OutboundHttp(int maxRetryAttempts = 3) =>
        new ResiliencePipelineBuilder()
            .AddRetry(new RetryStrategyOptions
            {
                ShouldHandle = new PredicateBuilder().Handle<Exception>(IsTransient),
                MaxRetryAttempts = maxRetryAttempts,
                BackoffType = DelayBackoffType.Exponential,
                UseJitter = true,
                Delay = TimeSpan.FromSeconds(1),
            })
            .AddCircuitBreaker(new CircuitBreakerStrategyOptions
            {
                ShouldHandle = new PredicateBuilder().Handle<Exception>(IsTransient),
                FailureRatio = 0.5,
                MinimumThroughput = 10,
                SamplingDuration = TimeSpan.FromSeconds(30),
                BreakDuration = TimeSpan.FromSeconds(30),
            })
            .AddTimeout(TimeSpan.FromSeconds(30))
            .Build();

    private static bool IsTransient(Exception ex) => ex switch
    {
        TimeoutRejectedException => true,
        BrokenCircuitException => false,
        TimeoutException => true,
        HttpRequestException => true,
        TaskCanceledException => true,
        IOException => true,
        _ => false,
    };
}
