using Integration.Abstractions;
using Integration.Core.Telemetry;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using NSubstitute;
using Shouldly;
using Subscription.Messaging;
using Subscription.Options;
using Subscription.Routing;
using Xunit;

namespace Subscription.Tests;

public sealed class SubscriptionRouterTests
{
    private const string Pattern =
        @"^/blobServices/default/containers/(?<container>[^/]+)/blobs/(?<publisher>[^/]+)/(?<interface>[^/]+)/(?<file>.+)$";

    private readonly IPipelineLedger _ledger = Substitute.For<IPipelineLedger>();
    private readonly IEnvelopeDispatcher _dispatcher = Substitute.For<IEnvelopeDispatcher>();

    [Fact]
    public async Task UnparseableSubjectIsRejected()
    {
        var router = Router(new SubscriptionOptions
        {
            SubjectPattern = @"^/nomatch/(?<container>x)$",
            Routes = [new RouteConfig { Then = "Q" }],
        }, new Dictionary<string, string?>());

        var outcome = await router.RouteAsync(Envelope(), CancellationToken.None);

        outcome.ShouldBeOfType<RoutingOutcome.Rejected>().Reason.ShouldBe(DeadLetterReasons.UnparseableSubject);
    }

    [Fact]
    public async Task NoMatchingRouteWithoutOtherwiseIsRejected()
    {
        var router = Router(new SubscriptionOptions
        {
            SubjectPattern = Pattern,
            Routes = [new RouteConfig { When = "compressed != null", Then = "DECOMPRESS_QUEUE" }],
        }, new Dictionary<string, string?>());

        var outcome = await router.RouteAsync(Envelope(), CancellationToken.None);

        outcome.ShouldBeOfType<RoutingOutcome.Rejected>().Reason.ShouldBe(DeadLetterReasons.NoRoute);
    }

    [Fact]
    public async Task RoutePointingAtAnUnconfiguredSettingIsRejected()
    {
        var router = Router(Options(), new Dictionary<string, string?>
        {
            ["Subscription:Routes:0:Then"] = "MISSING_SETTING",
        });

        var outcome = await router.RouteAsync(Envelope(), CancellationToken.None);

        outcome.ShouldBeOfType<RoutingOutcome.Rejected>().Reason.ShouldBe(DeadLetterReasons.RouteNotConfigured);
    }

    [Fact]
    public async Task HappyPathUpsertsLedgerAndDispatchesRewrittenEnvelope()
    {
        _ledger.TryCreateAsync(Arg.Any<PipelineLedgerRecord>(), Arg.Any<CancellationToken>())
            .Returns(ci => (PipelineLedgerRecord?)ci[0]);
        var router = Router(Options(), new Dictionary<string, string?>
        {
            ["Subscription:Routes:0:Then"] = "NEXT_QUEUE",
            ["NEXT_QUEUE"] = "transform-in",
        });

        var outcome = await router.RouteAsync(Envelope(), CancellationToken.None);

        outcome.ShouldBeOfType<RoutingOutcome.Dispatched>().QueueName.ShouldBe("transform-in");
        await _ledger.Received(1).TryCreateAsync(
            Arg.Is<PipelineLedgerRecord>(r =>
                r.Id == "partner-a:invoices:INV_1.csv" &&
                r.PartitionKey == "invoices" &&
                r.Status == LedgerStatus.Received),
            Arg.Any<CancellationToken>());
        await _dispatcher.Received(1).DispatchAsync(
            "transform-in",
            Arg.Is<PipelineEnvelope>(e => e.Publisher == "partner-a" && e.InterfaceName == "invoices"),
            Arg.Any<CancellationToken>());
    }

    private SubscriptionRouter Router(SubscriptionOptions options, Dictionary<string, string?> configValues)
    {
        var monitor = Substitute.For<IOptionsMonitor<SubscriptionOptions>>();
        monitor.CurrentValue.Returns(options);
        var configuration = new ConfigurationBuilder().AddInMemoryCollection(configValues).Build();
        return new SubscriptionRouter(
            monitor, configuration, _ledger, _dispatcher,
            new ConnectorTelemetry("subscription-test"),
            NullLogger<SubscriptionRouter>.Instance);
    }

    private static SubscriptionOptions Options() => new()
    {
        SubjectPattern = Pattern,
        Routes = [new RouteConfig { Then = "NEXT_QUEUE" }],
    };

    private static PipelineEnvelope Envelope() => new()
    {
        EventId = "evt-1",
        Publisher = "ignored",
        InterfaceName = "ignored",
        Source = new BlobLocation
        {
            AccountUri = "https://st.blob.core.windows.net",
            Container = "inbound",
            Path = "partner-a/invoices/INV_1.csv",
        },
    };
}
