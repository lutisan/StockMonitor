namespace StockMonitor.Mcp;

/// <summary>
/// Supplies MCP tools with a consistent <see cref="PortfolioSnapshot"/> of the open portfolio.
/// Waits for running operations to finish; if that takes longer than the timeout, returns the last
/// snapshot marked <see cref="PortfolioSnapshot.IsStale"/>, or fails with <see cref="PortfolioUnavailableException"/>.
/// </summary>
internal sealed class PortfolioSnapshotService
{
    /// <summary>Default time to wait for running operations before giving up.</summary>
    public static readonly TimeSpan DefaultWaitTimeout = TimeSpan.FromSeconds(10);

    private const string BusyMessage =
        "StockMonitor is busy (recalculating, syncing market data, importing, or waiting for input). Try again shortly.";

    private readonly IPortfolioReadSource _source;
    private readonly TimeProvider _timeProvider;
    private readonly string _appVersion;
    private readonly TimeSpan _waitTimeout;
    private PortfolioSnapshot? _lastSnapshot;

    /// <summary>Initializes a new instance of the <see cref="PortfolioSnapshotService"/> class.</summary>
    /// <param name="source">Read access to the open portfolio.</param>
    /// <param name="timeProvider">Clock for capture times and the wait timeout.</param>
    /// <param name="appVersion">StockMonitor version reported to MCP clients.</param>
    /// <param name="waitTimeout">How long to wait for running operations; defaults to <see cref="DefaultWaitTimeout"/>.</param>
    public PortfolioSnapshotService(
        IPortfolioReadSource source,
        TimeProvider timeProvider,
        string appVersion,
        TimeSpan? waitTimeout = null)
    {
        _source = source ?? throw new ArgumentNullException(nameof(source));
        _timeProvider = timeProvider ?? throw new ArgumentNullException(nameof(timeProvider));
        _appVersion = appVersion ?? string.Empty;
        _waitTimeout = waitTimeout ?? DefaultWaitTimeout;
    }

    /// <summary>Captures a fresh snapshot, or returns the last one marked stale if the app stays busy.</summary>
    /// <param name="cancellationToken">Cancels the request (for example when the MCP client disconnects).</param>
    /// <returns>The snapshot.</returns>
    /// <exception cref="PortfolioUnavailableException">No portfolio is loaded, or the app is busy and no earlier snapshot exists.</exception>
    public async Task<PortfolioSnapshot> GetSnapshotAsync(CancellationToken cancellationToken = default)
    {
        using CancellationTokenSource timeoutCts = new(_waitTimeout, _timeProvider);
        using CancellationTokenSource linkedCts =
            CancellationTokenSource.CreateLinkedTokenSource(cancellationToken, timeoutCts.Token);

        try
        {
            PortfolioSnapshot snapshot = await _source
                .ReadWhenIdleAsync(
                    context => PortfolioSnapshotBuilder.Build(context, _timeProvider.GetUtcNow().UtcDateTime, _appVersion),
                    linkedCts.Token)
                .ConfigureAwait(false);

            Volatile.Write(ref _lastSnapshot, snapshot);
            return snapshot;
        }
        catch (OperationCanceledException ex) when (!cancellationToken.IsCancellationRequested)
        {
            // Timed out, or the UI dispatcher shut down. Neither was requested by the caller.
            PortfolioSnapshot? last = Volatile.Read(ref _lastSnapshot);
            if (last is not null && timeoutCts.IsCancellationRequested)
            {
                return last with { IsStale = true };
            }

            throw new PortfolioUnavailableException(
                timeoutCts.IsCancellationRequested ? BusyMessage : "StockMonitor is shutting down.",
                ex);
        }
    }
}
