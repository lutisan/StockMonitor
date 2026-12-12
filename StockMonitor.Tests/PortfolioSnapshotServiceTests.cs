using StockMonitor.Mcp;
using StockMonitor.Services;

namespace StockMonitor.Tests;

/// <summary>
/// Unit tests for <see cref="PortfolioSnapshotService"/> and <see cref="DocumentActivityGate"/> verifying that MCP reads
/// wait for running operations, fall back to a stale snapshot when the app stays busy, and report clear errors.
/// </summary>
public sealed class PortfolioSnapshotServiceTests
{
    private static readonly TimeSpan ShortTimeout = TimeSpan.FromMilliseconds(100);

    private static PortfolioSnapshotService CreateService(FakePortfolioReadSource source) =>
        new(source, TimeProvider.System, "1.0.0", ShortTimeout);

    /// <summary>Verifies that an idle app returns a fresh snapshot.</summary>
    [Fact]
    public async Task GetSnapshotAsync_ReturnsFreshSnapshot_WhenIdle()
    {
        FakePortfolioReadSource source = new();
        PortfolioSnapshotService service = CreateService(source);

        PortfolioSnapshot snapshot = await service.GetSnapshotAsync();

        Assert.False(snapshot.IsStale);
        Assert.Equal(3, snapshot.Lots.Count);
        Assert.Equal("1.0.0", snapshot.AppState.AppVersion);
    }

    /// <summary>Verifies the busy error when the app stays busy and nothing was captured before.</summary>
    [Fact]
    public async Task GetSnapshotAsync_Throws_WhenBusyAndNoEarlierSnapshot()
    {
        FakePortfolioReadSource source = new() { IsBusy = true };
        PortfolioSnapshotService service = CreateService(source);

        PortfolioUnavailableException ex = await Assert.ThrowsAsync<PortfolioUnavailableException>(
            () => service.GetSnapshotAsync());

        Assert.Contains("busy", ex.Message, StringComparison.OrdinalIgnoreCase);
    }

    /// <summary>Verifies that the last snapshot is returned, marked stale, when the app stays busy.</summary>
    [Fact]
    public async Task GetSnapshotAsync_ReturnsStaleSnapshot_WhenBusyAfterEarlierSuccess()
    {
        FakePortfolioReadSource source = new();
        PortfolioSnapshotService service = CreateService(source);
        PortfolioSnapshot first = await service.GetSnapshotAsync();

        source.IsBusy = true;
        PortfolioSnapshot second = await service.GetSnapshotAsync();

        Assert.True(second.IsStale);
        Assert.Equal(first.CapturedAtUtc, second.CapturedAtUtc);
        Assert.Equal(first.Lots, second.Lots);
    }

    /// <summary>Verifies that cancellation by the caller is not turned into a busy error or stale result.</summary>
    [Fact]
    public async Task GetSnapshotAsync_PropagatesCallerCancellation()
    {
        FakePortfolioReadSource source = new();
        PortfolioSnapshotService service = CreateService(source);
        await service.GetSnapshotAsync();
        source.IsBusy = true;

        using CancellationTokenSource cts = new();
        cts.Cancel();

        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => service.GetSnapshotAsync(cts.Token));
    }

    /// <summary>Verifies that "not loaded yet" errors from the source reach the caller unchanged.</summary>
    [Fact]
    public async Task GetSnapshotAsync_PropagatesNotLoadedError()
    {
        FakePortfolioReadSource source = new() { Error = new PortfolioUnavailableException("not loaded") };
        PortfolioSnapshotService service = CreateService(source);

        PortfolioUnavailableException ex = await Assert.ThrowsAsync<PortfolioUnavailableException>(
            () => service.GetSnapshotAsync());

        Assert.Equal("not loaded", ex.Message);
    }

    /// <summary>Verifies that the gate reports idle only when every entered scope has been disposed.</summary>
    [Fact]
    public async Task DocumentActivityGate_WaitForIdle_CompletesAfterLastScopeEnds()
    {
        DocumentActivityGate gate = new();
        Assert.True(gate.IsIdle);
        Assert.True(gate.WaitForIdleAsync().IsCompletedSuccessfully);

        IDisposable outer = gate.Enter();
        IDisposable inner = gate.Enter();
        Task wait = gate.WaitForIdleAsync();
        Assert.False(gate.IsIdle);

        inner.Dispose();
        inner.Dispose(); // idempotent
        Assert.False(gate.IsIdle);
        Assert.False(wait.IsCompleted);

        outer.Dispose();
        await wait.WaitAsync(TimeSpan.FromSeconds(5));
        Assert.True(gate.IsIdle);
    }

    /// <summary>Verifies that a wait can be cancelled while an operation is still running.</summary>
    [Fact]
    public async Task DocumentActivityGate_WaitForIdle_CanBeCancelled()
    {
        DocumentActivityGate gate = new();
        using IDisposable scope = gate.Enter();
        using CancellationTokenSource cts = new();

        Task wait = gate.WaitForIdleAsync(cts.Token);
        cts.Cancel();

        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => wait);
        Assert.False(gate.IsIdle);
    }
}
