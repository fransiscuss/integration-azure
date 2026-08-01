using Microsoft.Azure.Functions.Worker;
using Microsoft.Extensions.Logging;
using Publish.Polling;

namespace Publish.Functions;

/// <summary>The timer trigger behind the SFTP poll. The lease is taken here, before any
/// SFTP work, so a scaled-out deployment never has two instances downloading and archiving
/// the same remote file.</summary>
public sealed partial class PublishFunction(
    IPollLock pollLock,
    IPublishPoller poller,
    ILogger<PublishFunction> logger)
{
    [Function("PublishPoll")]
    public async Task Run([TimerTrigger("%SCHEDULE%")] TimerInfo timer, CancellationToken ct)
    {
        await using var lease = await pollLock.TryAcquireAsync(ct);
        if (lease is null)
        {
            LogPollSkipped(timer.ScheduleStatus?.Next);
            return;
        }

        await poller.RunAsync(ct);
    }

    [LoggerMessage(Level = LogLevel.Information, Message = "Poll lease is held by another instance; skipping this run (next scheduled {nextRun})")]
    private partial void LogPollSkipped(DateTimeOffset? nextRun);
}
