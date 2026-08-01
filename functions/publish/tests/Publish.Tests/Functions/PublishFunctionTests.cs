using Microsoft.Azure.Functions.Worker;
using Microsoft.Extensions.Logging.Abstractions;
using NSubstitute;
using Publish.Functions;
using Publish.Polling;
using Xunit;

namespace Publish.Tests.Functions;

public class PublishFunctionTests
{
    [Fact]
    public async Task Does_not_enter_the_poll_body_when_the_lease_is_not_acquired()
    {
        var pollLock = Substitute.For<IPollLock>();
        pollLock.TryAcquireAsync(Arg.Any<CancellationToken>())
            .Returns(Task.FromResult<IAsyncDisposable?>(null));
        var poller = Substitute.For<IPublishPoller>();
        var sut = new PublishFunction(pollLock, poller, NullLogger<PublishFunction>.Instance);

        await sut.Run(new TimerInfo(), CancellationToken.None);

        await poller.DidNotReceive().RunAsync(Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task Polls_once_and_releases_the_lease_when_acquired()
    {
        var lease = Substitute.For<IAsyncDisposable>();
        var pollLock = Substitute.For<IPollLock>();
        pollLock.TryAcquireAsync(Arg.Any<CancellationToken>()).Returns(lease);
        var poller = Substitute.For<IPublishPoller>();
        var sut = new PublishFunction(pollLock, poller, NullLogger<PublishFunction>.Instance);

        await sut.Run(new TimerInfo(), CancellationToken.None);

        await poller.Received(1).RunAsync(Arg.Any<CancellationToken>());
        await lease.Received(1).DisposeAsync();
    }
}
