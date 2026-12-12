using System.ComponentModel;
using ModelContextProtocol.Server;
using StockMonitor.Mcp.Dtos;

namespace StockMonitor.Mcp.Tools;

/// <summary>MCP tool reporting what StockMonitor currently has open.</summary>
/// <param name="snapshots">Source of consistent portfolio snapshots.</param>
[McpServerToolType]
internal sealed class AppStateTools(PortfolioSnapshotService snapshots)
{
    /// <summary>Returns the state of the running app.</summary>
    /// <param name="cancellationToken">Cancelled when the client abandons the request.</param>
    /// <returns>App state with capture time and stale flag.</returns>
    [McpServerTool(
        Name = "get_app_state",
        Title = "StockMonitor app state",
        ReadOnly = true,
        Destructive = false,
        Idempotent = true,
        OpenWorld = false,
        UseStructuredContent = true)]
    [Description(
        "Returns what StockMonitor currently has open: portfolio file path (null if unsaved), whether it is " +
        "password-protected or has unsaved changes, broker account number and report date, the base currency used " +
        "for every '*Base' amount, the last market-data sync time, and counts of open/closed lots, tickers, cash " +
        "operations and dividends. Call this first to learn the base currency and how fresh the prices are.")]
    public async Task<AppStateResult> GetAppStateAsync(CancellationToken cancellationToken)
    {
        PortfolioSnapshot snapshot = await snapshots.GetSnapshotAsync(cancellationToken).ConfigureAwait(false);
        return new AppStateResult(snapshot.AppState, snapshot.CapturedAtUtc, snapshot.IsStale);
    }
}
