namespace StockMonitor.Services;

/// <summary>
/// Counts operations that may change the open <c>PortfolioDocument</c>, including work that continues on
/// background threads (recalculation, market sync, FX updates, imports), and lets readers wait until none is running.
/// </summary>
/// <remarks>
/// Scopes are entered on the UI thread when an operation starts. A reader on the UI thread that observes
/// <see cref="IsIdle"/> and then reads synchronously therefore cannot overlap any background change.
/// Nested scopes are allowed. All members are thread-safe.
/// </remarks>
internal sealed class DocumentActivityGate
{
    private readonly object _sync = new();
    private int _depth;
    private TaskCompletionSource? _idleSignal;

    /// <summary>Gets a value indicating whether no document operation is running.</summary>
    public bool IsIdle
    {
        get
        {
            lock (_sync)
            {
                return _depth == 0;
            }
        }
    }

    /// <summary>Marks the start of an operation; dispose the returned scope when it finishes.</summary>
    /// <returns>A scope that ends the operation when disposed. Disposing it more than once has no effect.</returns>
    public IDisposable Enter()
    {
        lock (_sync)
        {
            _depth++;
        }

        return new Scope(this);
    }

    /// <summary>
    /// Returns a task that completes when no operation is running. It may complete just before a new
    /// operation starts, so callers re-check <see cref="IsIdle"/> on the UI thread before reading.
    /// </summary>
    /// <param name="cancellationToken">Cancels the wait.</param>
    /// <returns>A task completing when the gate becomes idle.</returns>
    public Task WaitForIdleAsync(CancellationToken cancellationToken = default)
    {
        lock (_sync)
        {
            if (_depth == 0)
            {
                return Task.CompletedTask;
            }

            _idleSignal ??= new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
            return _idleSignal.Task.WaitAsync(cancellationToken);
        }
    }

    private void Exit()
    {
        TaskCompletionSource? toComplete = null;
        lock (_sync)
        {
            if (_depth == 0)
            {
                throw new InvalidOperationException("DocumentActivityGate exited more times than it was entered.");
            }

            _depth--;
            if (_depth == 0)
            {
                toComplete = _idleSignal;
                _idleSignal = null;
            }
        }

        toComplete?.TrySetResult();
    }

    private sealed class Scope(DocumentActivityGate owner) : IDisposable
    {
        private int _disposed;

        public void Dispose()
        {
            if (Interlocked.Exchange(ref _disposed, 1) == 0)
            {
                owner.Exit();
            }
        }
    }
}
