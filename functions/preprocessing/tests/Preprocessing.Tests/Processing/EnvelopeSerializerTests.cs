using System.Text.Json;
using Integration.Abstractions;
using Preprocessing.Processing;
using Shouldly;
using Xunit;

namespace Preprocessing.Tests.Processing;

public sealed class EnvelopeSerializerTests
{
    private static readonly PipelineEnvelope Envelope = new()
    {
        EventId = "evt-1",
        Publisher = "partner-a",
        InterfaceName = "invoices",
        Subscriber = "partner-b",
        CorrelationId = "corr-9",
        Source = new BlobLocation
        {
            AccountUri = "https://stpayload.blob.core.windows.net",
            Container = "encrypted",
            Path = "in/invoice-1.xml.pgp",
        },
        ConfigBlobUri = "https://stconfig.blob.core.windows.net/preprocessing-config/partner-a-invoices.yaml",
        ConfigETag = "\"etag-1\"",
    };

    [Fact]
    public void Round_trips_all_business_fields()
    {
        var parsed = EnvelopeSerializer.TryDeserialize(EnvelopeSerializer.Serialize(Envelope));

        parsed.ShouldNotBeNull();
        parsed.EventId.ShouldBe(Envelope.EventId);
        parsed.Publisher.ShouldBe(Envelope.Publisher);
        parsed.InterfaceName.ShouldBe(Envelope.InterfaceName);
        parsed.Subscriber.ShouldBe(Envelope.Subscriber);
        parsed.CorrelationId.ShouldBe(Envelope.CorrelationId);
        parsed.ConfigBlobUri.ShouldBe(Envelope.ConfigBlobUri);
        parsed.ConfigETag.ShouldBe(Envelope.ConfigETag);
        parsed.Source.Container.ShouldBe(Envelope.Source.Container);
        parsed.Source.Path.ShouldBe(Envelope.Source.Path);
    }

    [Fact]
    public void Returns_null_for_a_garbage_body()
    {
        EnvelopeSerializer.TryDeserialize(new BinaryData("not json at all")).ShouldBeNull();
    }

    [Fact]
    public void Returns_null_when_a_required_member_is_missing()
    {
        // No eventId — a retry would never fix this, so the trigger dead-letters it.
        var body = new BinaryData(JsonSerializer.Serialize(new
        {
            publisher = "partner-a",
            interfaceName = "invoices",
            source = new { accountUri = "https://a", container = "c", path = "p" },
        }));

        EnvelopeSerializer.TryDeserialize(body).ShouldBeNull();
    }
}
