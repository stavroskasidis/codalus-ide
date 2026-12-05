namespace Codalus.Benchmarks.Harness.Platform;

/// <summary>
/// The highest private memory a process tree had at a sample, every 500 ms from its creation until it's disposed: what a
/// solution's open needs at its worst (#659: the language host's background pass), where <see cref="ProcessTree.Memory"/>
/// says what it keeps once ready.
/// </summary>
internal sealed class MemorySampler : IAsyncDisposable
{
    private readonly int _rootPid;
    private readonly CancellationTokenSource _stop = new();
    private readonly Task _loop;
    private long _peak;

    public MemorySampler(int rootPid)
    {
        _rootPid = rootPid;
        _loop = Task.Run(LoopAsync);
    }

    /// <summary>The highest private bytes sampled so far, a sample now included.</summary>
    public long PeakPrivateBytes
    {
        get
        {
            Sample();
            return Interlocked.Read(ref _peak);
        }
    }

    private async Task LoopAsync()
    {
        while (!_stop.IsCancellationRequested)
        {
            Sample();
            try
            {
                await Task.Delay(500, _stop.Token).ConfigureAwait(false);
            }
            catch (OperationCanceledException)
            {
                return;
            }
        }
    }

    private void Sample()
    {
        var now = ProcessTree.Memory(_rootPid).PrivateBytes;
        long seen;
        do
        {
            seen = Interlocked.Read(ref _peak);
        }
        while (now > seen && Interlocked.CompareExchange(ref _peak, now, seen) != seen);
    }

    public async ValueTask DisposeAsync()
    {
        await _stop.CancelAsync().ConfigureAwait(false);
        await _loop.ConfigureAwait(false);
        _stop.Dispose();
    }
}
