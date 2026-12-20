using System;
using System.Threading;

namespace Jellyfin.Plugin.SportsHub.Services;

/// <summary>
/// Keeps channel tests out of viewers' way: a provider may allow only a few streams at once, so a running test stops the
/// moment someone starts to play something, and none starts for a while after.
/// </summary>
public sealed class StreamActivity
{
    /// <summary>How long tests wait after someone starts to play something. By then Jellyfin lists the session as playing.</summary>
    internal static readonly TimeSpan Pause = TimeSpan.FromMinutes(2);

    private readonly Lock _lock = new();
    private readonly TimeProvider _time;
    private DateTimeOffset _quietFrom = DateTimeOffset.MinValue;
    private CancellationTokenSource? _test;
    private int _open;

    /// <summary>
    /// Initializes a new instance of the <see cref="StreamActivity"/> class.
    /// </summary>
    public StreamActivity()
        : this(TimeProvider.System)
    {
    }

    /// <summary>
    /// Initializes a new instance of the <see cref="StreamActivity"/> class.
    /// </summary>
    /// <param name="time">The clock.</param>
    internal StreamActivity(TimeProvider time)
    {
        _time = time;
    }

    /// <summary>
    /// Says that a viewer is starting something: stops a running test.
    /// </summary>
    public void ViewerStarting()
    {
        lock (_lock)
        {
            _quietFrom = _time.GetUtcNow() + Pause;
            _test?.Cancel();
        }
    }

    /// <summary>
    /// Says that Sports Hub is passing a stream on to a viewer.
    /// </summary>
    /// <returns>Dispose it when the stream ends.</returns>
    public IDisposable Watching()
    {
        ViewerStarting();
        Interlocked.Increment(ref _open);
        return new Ending(() => Interlocked.Decrement(ref _open));
    }

    /// <summary>
    /// Starts a test if no viewer is in the way.
    /// </summary>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>A token source that is canceled when a viewer starts something, or <c>null</c> when a test must wait. Dispose it through <see cref="EndTest"/>.</returns>
    internal CancellationTokenSource? TryStartTest(CancellationToken cancellationToken)
    {
        lock (_lock)
        {
            if (_test is not null || Volatile.Read(ref _open) > 0 || _time.GetUtcNow() < _quietFrom)
            {
                return null;
            }

            _test = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
            return _test;
        }
    }

    /// <summary>
    /// Ends the running test.
    /// </summary>
    internal void EndTest()
    {
        lock (_lock)
        {
            _test?.Dispose();
            _test = null;
        }
    }

    private sealed class Ending(Action end) : IDisposable
    {
        private Action? _end = end;

        public void Dispose() => Interlocked.Exchange(ref _end, null)?.Invoke();
    }
}
