using System.Collections.Concurrent;
using Azure.Core;
using Azure.Messaging;
using Azure.Messaging.EventGrid;
using Azure.Messaging.ServiceBus;
using Facade.Mapping;
using Facade.Options;
using Integration.Abstractions.Expressions;
using Polly;

namespace Facade.Sinks;

/// <summary>Publishes a mapped CloudEvent to whichever sinks a route configures. Clients are
/// cached per endpoint/queue for the life of the host — created lazily so an unused sink kind
/// costs nothing.</summary>
public sealed class FacadeSinkPublisher(
    TokenCredential credential,
    ServiceBusClient serviceBusClient,
    IExpressionEvaluator evaluator,
    ResiliencePipeline resilience)
{
    private readonly ConcurrentDictionary<string, EventGridPublisherClient> _eventGridClients = new();
    private readonly ConcurrentDictionary<string, ServiceBusSender> _serviceBusSenders = new();

    public async Task<SinkPublishResult> PublishAsync(
        SinkConfig sink, MappedCloudEvent mapped, string binding, ExpressionContext context, CancellationToken ct)
    {
        try
        {
            switch (sink)
            {
                case EventGridSinkConfig eventGrid:
                    await PublishToEventGridAsync(eventGrid, mapped, ct);
                    return SinkPublishResult.Ok();

                case ServiceBusSinkConfig serviceBus:
                    await PublishToServiceBusAsync(serviceBus, mapped, binding, context, ct);
                    return SinkPublishResult.Ok();

                default:
                    return SinkPublishResult.Failed($"unsupported sink kind '{sink.Kind}'");
            }
        }
        catch (Exception ex)
        {
            return SinkPublishResult.Failed(ex.Message);
        }
    }

    private async Task PublishToEventGridAsync(EventGridSinkConfig sink, MappedCloudEvent mapped, CancellationToken ct)
    {
        var client = _eventGridClients.GetOrAdd(sink.Endpoint, ep => new EventGridPublisherClient(new Uri(ep), credential));

        var dataContentType = mapped.Attributes.GetValueOrDefault("datacontenttype", "application/json");
        var data = mapped.Data is null ? null : BinaryData.FromString(mapped.Data.ToJsonString());
        var cloudEvent = new CloudEvent(mapped.Attributes["source"], mapped.Attributes["type"], data, dataContentType)
        {
            Id = mapped.Attributes["id"],
        };

        if (mapped.Attributes.TryGetValue("subject", out var subject))
        {
            cloudEvent.Subject = subject;
        }

        if (mapped.Attributes.TryGetValue("time", out var time) && DateTimeOffset.TryParse(time, out var parsedTime))
        {
            cloudEvent.Time = parsedTime;
        }

        foreach (var (key, value) in CloudEventMapper.ExtensionsOnly(mapped))
        {
            cloudEvent.ExtensionAttributes[key] = value;
        }

        await resilience.ExecuteAsync(async token => await client.SendEventAsync(cloudEvent, token), ct);
    }

    private async Task PublishToServiceBusAsync(
        ServiceBusSinkConfig sink, MappedCloudEvent mapped, string binding, ExpressionContext context, CancellationToken ct)
    {
        var sender = _serviceBusSenders.GetOrAdd(sink.QueueOrTopic, serviceBusClient.CreateSender);

        var isStructured = binding == "structured";
        var body = isStructured ? mapped.Envelope.ToJsonString() : mapped.Data?.ToJsonString() ?? "null";
        var message = new ServiceBusMessage(body)
        {
            ContentType = isStructured ? "application/cloudevents+json" : mapped.Attributes.GetValueOrDefault("datacontenttype", "application/json"),
        };

        if (sink.MessageId is not null)
        {
            message.MessageId = evaluator.EvaluateTemplate(sink.MessageId, context);
        }

        if (sink.SessionId is not null)
        {
            message.SessionId = evaluator.EvaluateTemplate(sink.SessionId, context);
        }

        if (!isStructured)
        {
            foreach (var (key, value) in mapped.Attributes)
            {
                message.ApplicationProperties[$"ce-{key}"] = value;
            }
        }

        foreach (var (key, expression) in sink.ApplicationProperties)
        {
            message.ApplicationProperties[key] = evaluator.EvaluateTemplate(expression, context);
        }

        await resilience.ExecuteAsync(async token => await sender.SendMessageAsync(message, token), ct);
    }
}
