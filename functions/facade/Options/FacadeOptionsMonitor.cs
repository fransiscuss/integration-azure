using Microsoft.Extensions.Options;

namespace Facade.Options;

/// <summary>Polls the route-table blob on <paramref name="pollInterval"/> and republishes a
/// freshly parsed <see cref="FacadeOptions"/> to every <see cref="OnChange"/> subscriber —
/// the strongly-typed equivalent of <c>BlobConfigurationProvider</c>'s reload token, needed
/// here because the route table's shape doesn't flatten into <c>IConfiguration</c> cleanly.</summary>
public sealed class FacadeOptionsMonitor : IOptionsMonitor<FacadeOptions>, IDisposable
{
    private readonly FacadeConfigLoader _loader;
    private readonly string _container;
    private readonly string _blobName;
    private readonly PeriodicTimer _timer;
    private readonly CancellationTokenSource _cts = new();
    private readonly Task _pollLoop;
    private readonly object _gate = new();
    private readonly List<Action<FacadeOptions, string?>> _listeners = [];
    private FacadeOptions _current;

    public FacadeOptionsMonitor(FacadeConfigLoader loader, string container, string blobName, TimeSpan pollInterval)
    {
        _loader = loader;
        _container = container;
        _blobName = blobName;
        _current = _loader.LoadAsync(container, blobName, CancellationToken.None).GetAwaiter().GetResult();
        _timer = new PeriodicTimer(pollInterval);
        _pollLoop = Task.Run(PollLoopAsync);
    }

    public FacadeOptions CurrentValue => _current;

    public FacadeOptions Get(string? name) => _current;

    public IDisposable OnChange(Action<FacadeOptions, string?> listener)
    {
        lock (_gate)
        {
            _listeners.Add(listener);
        }

        return new Unsubscriber(this, listener);
    }

    private async Task PollLoopAsync()
    {
        try
        {
            while (await _timer.WaitForNextTickAsync(_cts.Token))
            {
                var updated = await _loader.LoadAsync(_container, _blobName, _cts.Token);
                _current = updated;

                List<Action<FacadeOptions, string?>> snapshot;
                lock (_gate)
                {
                    snapshot = [.. _listeners];
                }

                foreach (var listener in snapshot)
                {
                    listener(updated, null);
                }
            }
        }
        catch (OperationCanceledException)
        {
            // disposal
        }
    }

    public void Dispose()
    {
        _cts.Cancel();
        _timer.Dispose();
        _cts.Dispose();
    }

    private sealed class Unsubscriber(FacadeOptionsMonitor owner, Action<FacadeOptions, string?> listener) : IDisposable
    {
        public void Dispose()
        {
            lock (owner._gate)
            {
                owner._listeners.Remove(listener);
            }
        }
    }
}
