using System.Text;
using System.Text.RegularExpressions;
using Azure.Storage.Blobs;
using Azure.Storage.Blobs.Models;
using Integration.Connectors.Sftp;
using Integration.Core.Expressions;
using Integration.Core.Telemetry;
using Microsoft.Extensions.Logging.Abstractions;
using NSubstitute;
using NSubstitute.ExceptionExtensions;
using Publish.Options;
using Publish.Polling;
using Shouldly;
using Xunit;

namespace Publish.Tests.Polling;

public class PublishPollerTests
{
    private static readonly SftpFileInfo Invoice = new(
        "/outbound/INV_20240115_093000.zip", "INV_20240115_093000.zip", 1024, DateTime.UtcNow.AddMinutes(-10));

    private static PublishOptions Options(string onSuccess = "archive", params PublishDestination[] destinations) => new()
    {
        Sftp = new SftpOptions { Host = "sftp.example.com", Username = "u", Password = "p" },
        InDirectory = "/outbound",
        FilePattern = @"^INV_(?<ts>\d{8}_\d{6})\.zip$",
        MinAge = TimeSpan.FromMinutes(5),
        OnSuccess = onSuccess,
        ArchiveDirectory = "/outbound/archive",
        Destinations = destinations.Length > 0
            ? destinations
            : [new PublishDestination { Container = "invoices", PathPrefix = "inbound", FileNameTemplate = "INV_${$route['ts']}.zip" }],
    };

    private static PublishPoller CreatePoller(ISftpClient sftp, BlobServiceClient blobs, PublishOptions options) =>
        new(sftp, blobs, new ExpressionEvaluator(), Microsoft.Extensions.Options.Options.Create(options),
            new ConnectorTelemetry("publish-test"), NullLogger<PublishPoller>.Instance);

    private static ISftpClient SftpWith(params SftpFileInfo[] files)
    {
        var sftp = Substitute.For<ISftpClient>();
        sftp.ListAsync(Arg.Any<string>(), Arg.Any<Regex>(), Arg.Any<TimeSpan>(), Arg.Any<CancellationToken>())
            .Returns(files);
        sftp.OpenReadAsync(Arg.Any<string>(), Arg.Any<CancellationToken>())
            .Returns(_ => new MemoryStream(Encoding.UTF8.GetBytes("zip-content")));
        return sftp;
    }

    /// <summary>Records every container/blob path whose upload completes; GetBlobClient
    /// alone proves nothing, since the poller resolves the client before opening the
    /// source stream that may fail.</summary>
    private sealed class FakeBlobs
    {
        public List<(string Container, string Path)> Requested { get; } = [];

        public BlobServiceClient Client { get; }

        public FakeBlobs()
        {
            Client = Substitute.For<BlobServiceClient>();
            Client.GetBlobContainerClient(Arg.Any<string>()).Returns(ci =>
            {
                var containerName = ci.Arg<string>();
                var container = Substitute.For<BlobContainerClient>();
                container.GetBlobClient(Arg.Any<string>()).Returns(ci2 =>
                {
                    var path = ci2.Arg<string>();
                    var blob = Substitute.For<BlobClient>();
                    blob.UploadAsync(Arg.Any<Stream>(), Arg.Any<bool>(), Arg.Any<CancellationToken>())
                        .Returns(_ =>
                        {
                            Requested.Add((containerName, path));
                            return Task.FromResult(Azure.Response.FromValue<BlobContentInfo>(null!, new FakeResponse()));
                        });
                    return blob;
                });
                return container;
            });
        }
    }

    // Azure.Response is abstract with no public ctor; only needed so UploadAsync returns non-null
    private sealed class FakeResponse : Azure.Response
    {
        public override int Status => 201;

        public override string ReasonPhrase => "Created";

        public override Stream? ContentStream { get => null; set { } }

        public override string ClientRequestId { get => "test"; set { } }

        public override void Dispose()
        {
        }

        protected override bool ContainsHeader(string name) => false;

        protected override IEnumerable<Azure.Core.HttpHeader> EnumerateHeaders() => [];

        protected override bool TryGetHeader(string name, out string value)
        {
            value = null!;
            return false;
        }

        protected override bool TryGetHeaderValues(string name, out IEnumerable<string> values)
        {
            values = null!;
            return false;
        }
    }

    [Fact]
    public async Task Passes_configured_pattern_and_min_age_to_the_listing()
    {
        var sftp = SftpWith();
        var poller = CreatePoller(sftp, new FakeBlobs().Client, Options());

        await poller.RunAsync(CancellationToken.None);

        await sftp.Received(1).ListAsync(
            "/outbound",
            Arg.Is<Regex>(r => r.IsMatch("INV_20240115_093000.zip") && !r.IsMatch("notes.txt")),
            TimeSpan.FromMinutes(5),
            Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task Fans_out_to_every_destination_with_token_substituted_names()
    {
        var destinations = new[]
        {
            new PublishDestination { Container = "invoices", PathPrefix = "inbound", FileNameTemplate = "INV_${$route['ts']}.zip" },
            new PublishDestination { Container = "audit", PathPrefix = "erp", FileNameTemplate = "${$route['ts']}_invoice.zip" },
        };
        var sftp = SftpWith(Invoice);
        var blobs = new FakeBlobs();
        var poller = CreatePoller(sftp, blobs.Client, Options(destinations: destinations));

        var published = await poller.RunAsync(CancellationToken.None);

        published.ShouldBe(1);
        blobs.Requested.ShouldBe([
            ("invoices", "inbound/INV_20240115_093000.zip"),
            ("audit", "erp/20240115_093000_invoice.zip"),
        ]);
    }

    [Fact]
    public async Task Archives_the_remote_file_after_a_successful_fan_out()
    {
        var sftp = SftpWith(Invoice);
        var poller = CreatePoller(sftp, new FakeBlobs().Client, Options("archive"));

        await poller.RunAsync(CancellationToken.None);

        await sftp.Received(1).RenameAsync(
            "/outbound/INV_20240115_093000.zip", "/outbound/archive/INV_20240115_093000.zip", Arg.Any<CancellationToken>());
        await sftp.DidNotReceive().DeleteAsync(Arg.Any<string>(), Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task Deletes_the_remote_file_when_configured()
    {
        var sftp = SftpWith(Invoice);
        var poller = CreatePoller(sftp, new FakeBlobs().Client, Options("delete"));

        await poller.RunAsync(CancellationToken.None);

        await sftp.Received(1).DeleteAsync("/outbound/INV_20240115_093000.zip", Arg.Any<CancellationToken>());
        await sftp.DidNotReceive().RenameAsync(Arg.Any<string>(), Arg.Any<string>(), Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task Leaves_everything_alone_when_the_listing_fails()
    {
        var sftp = Substitute.For<ISftpClient>();
        sftp.ListAsync(Arg.Any<string>(), Arg.Any<Regex>(), Arg.Any<TimeSpan>(), Arg.Any<CancellationToken>())
            .Throws(new IOException("connection reset"));
        var poller = CreatePoller(sftp, new FakeBlobs().Client, Options());

        var published = await poller.RunAsync(CancellationToken.None);

        published.ShouldBe(0);
        await sftp.DidNotReceive().OpenReadAsync(Arg.Any<string>(), Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task Continues_with_the_rest_of_the_batch_when_one_file_fails()
    {
        var good = new SftpFileInfo("/outbound/INV_20240115_093000.zip", "INV_20240115_093000.zip", 1, DateTime.UtcNow.AddMinutes(-10));
        var bad = new SftpFileInfo("/outbound/INV_20240116_101500.zip", "INV_20240116_101500.zip", 1, DateTime.UtcNow.AddMinutes(-10));
        var sftp = SftpWith(bad, good);
        sftp.OpenReadAsync(bad.FullPath, Arg.Any<CancellationToken>()).Throws(new IOException("permission denied"));
        var blobs = new FakeBlobs();
        var poller = CreatePoller(sftp, blobs.Client, Options());

        var published = await poller.RunAsync(CancellationToken.None);

        published.ShouldBe(1);
        blobs.Requested.ShouldBe([("invoices", "inbound/INV_20240115_093000.zip")]);
        await sftp.Received(1).RenameAsync(good.FullPath, Arg.Any<string>(), Arg.Any<CancellationToken>());
        await sftp.DidNotReceive().RenameAsync(bad.FullPath, Arg.Any<string>(), Arg.Any<CancellationToken>());
    }
}
