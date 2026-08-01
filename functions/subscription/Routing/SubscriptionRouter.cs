using Integration.Abstractions;
using Integration.Core.Ledger;
using Integration.Core.Telemetry;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using Subscription.Messaging;
using Subscription.Options;

namespace Subscription.Routing;

/// <summary>The routing pipeline: parse the subject, resolve the subscriber's instance
/// config, evaluate the branch table, upsert the ledger, dispatch. The ledger write comes
/// before dispatch deliberately — a crash between the two is recovered on redelivery, where
/// <c>TryCreateAsync</c> returning <see langword="null"/> means "already routed once,
/// resume" rather than "duplicate, drop".</summary>
public sealed class SubscriptionRouter(
    IOptionsMonitor<SubscriptionOptions> options,
    IConfiguration configuration,
    IPipelineLedger ledger,
    IEnvelopeDispatcher dispatcher,
    ConnectorTelemetry telemetry,
    ILogger<SubscriptionRouter> logger)
{
    public async Task<RoutingOutcome> RouteAsync(PipelineEnvelope envelope, CancellationToken ct)
    {
        var config = options.CurrentValue;

        var subject = SubjectParser.BuildSubject(envelope.Source);
        var parsed = SubjectParser.TryParse(subject, config.SubjectPattern);
        if (parsed is null)
        {
            return new RoutingOutcome.Rejected(
                DeadLetterReasons.UnparseableSubject,
                $"subject '{subject}' did not match the configured subjectPattern");
        }

        using var activity = telemetry.StartActivity("subscription.route", parsed.Publisher, parsed.Interface, parsed.FileName);

        var context = BuildContext(envelope, parsed);
        if (context is null)
        {
            return new RoutingOutcome.Rejected(
                DeadLetterReasons.UnknownSubscriber,
                $"subscriber '{envelope.Subscriber}' has no entry under subscribers: in the routing config");
        }

        var then = RouteTableEvaluator.Evaluate(config.Routes, context);
        if (then is null)
        {
            return new RoutingOutcome.Rejected(
                DeadLetterReasons.NoRoute,
                "no route matched and the routing table has no otherwise entry");
        }

        var queueName = configuration[then];
        if (string.IsNullOrEmpty(queueName))
        {
            return new RoutingOutcome.Rejected(
                DeadLetterReasons.RouteNotConfigured,
                $"route resolved to app setting '{then}', which is not configured");
        }

        await UpsertLedgerAsync(envelope, parsed, ct);

        var outbound = envelope with
        {
            Publisher = parsed.Publisher,
            InterfaceName = parsed.Interface,
            FileNameTokens = parsed.Tokens,
            CorrelationId = envelope.CorrelationId ?? envelope.EventId,
        };
        await dispatcher.DispatchAsync(queueName, outbound, ct);
        activity?.SetTag("subscription.queue", queueName);

        return new RoutingOutcome.Dispatched(queueName);
    }

    /// <summary>Predicate context = the subscriber's free-form instance config (flattened,
    /// colons become dots) with the subject's named groups on top, so a group always wins a
    /// name collision. Returns <see langword="null"/> when the config names subscribers but
    /// not this one.</summary>
    private Dictionary<string, string?>? BuildContext(PipelineEnvelope envelope, ParsedSubject parsed)
    {
        var context = new Dictionary<string, string?>(StringComparer.Ordinal);

        var subscribers = configuration.GetSection("Subscription:Subscribers").GetChildren().ToList();
        if (envelope.Subscriber is not null)
        {
            if (subscribers.Count > 0 && subscribers.All(s => !string.Equals(s.Key, envelope.Subscriber, StringComparison.OrdinalIgnoreCase)))
            {
                return null;
            }

            var section = configuration.GetSection($"Subscription:Subscribers:{envelope.Subscriber}");
            foreach (var (key, value) in section.AsEnumerable())
            {
                if (value is not null && key.Length > section.Path.Length)
                {
                    context[key[(section.Path.Length + 1)..].Replace(':', '.')] = value;
                }
            }
        }

        context["container"] = parsed.Container;
        context["publisher"] = parsed.Publisher;
        context["interface"] = parsed.Interface;
        context["file"] = parsed.FileName;
        foreach (var (key, value) in parsed.Tokens)
        {
            context[key] = value;
        }

        return context;
    }

    private async Task UpsertLedgerAsync(PipelineEnvelope envelope, ParsedSubject parsed, CancellationToken ct)
    {
        var now = DateTimeOffset.UtcNow;
        var record = new PipelineLedgerRecord
        {
            Id = LedgerIdFactory.CreateId(parsed.Publisher, parsed.Interface, parsed.FileName),
            PartitionKey = LedgerIdFactory.PartitionKey(parsed.Interface),
            Publisher = parsed.Publisher,
            InterfaceName = parsed.Interface,
            Subscriber = envelope.Subscriber,
            FileName = parsed.FileName,
            Status = LedgerStatus.Received,
            CreatedAt = now,
            UpdatedAt = now,
        };

        if (await ledger.TryCreateAsync(record, ct) is null)
        {
            if (logger.IsEnabled(LogLevel.Information))
            {
                logger.LogInformation(
                    "Ledger record {LedgerId} already exists; treating this delivery as a resume after a failed attempt",
                    record.Id);
            }
        }
    }
}
