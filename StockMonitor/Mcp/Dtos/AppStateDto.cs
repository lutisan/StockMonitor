namespace StockMonitor.Mcp.Dtos;

/// <summary>State of the running StockMonitor app, as reported to MCP clients.</summary>
/// <param name="File">Full path of the opened portfolio file, or <see langword="null"/> for an unsaved document.</param>
/// <param name="IsEncrypted">Whether the opened file is password-protected.</param>
/// <param name="HasUnsavedChanges">Whether the document has changes that are not saved yet.</param>
/// <param name="AccountNumber">Broker account number from the imported report.</param>
/// <param name="ReportGeneratedUtc">When the imported broker report was generated (UTC).</param>
/// <param name="BaseCurrency">Currency of every <c>*Base</c> amount in all responses.</param>
/// <param name="LastMarketSyncUtc">Last Yahoo/ECB sync (UTC), or <see langword="null"/> if never synced.</param>
/// <param name="OpenLots">Number of open lots.</param>
/// <param name="ClosedLots">Number of closed lots.</param>
/// <param name="Tickers">Number of distinct tickers across all lots.</param>
/// <param name="CashOperations">Number of imported cash operations.</param>
/// <param name="Dividends">Number of dividend records.</param>
/// <param name="StatusMessage">Current status-bar message.</param>
/// <param name="AppVersion">StockMonitor version.</param>
public sealed record AppStateDto(
    string? File,
    bool IsEncrypted,
    bool HasUnsavedChanges,
    string AccountNumber,
    DateTime ReportGeneratedUtc,
    string BaseCurrency,
    DateTime? LastMarketSyncUtc,
    int OpenLots,
    int ClosedLots,
    int Tickers,
    int CashOperations,
    int Dividends,
    string StatusMessage,
    string AppVersion);

/// <summary>Result of the <c>get_app_state</c> tool.</summary>
/// <param name="State">State of the app.</param>
/// <param name="CapturedAtUtc">When the data was read from the app (UTC).</param>
/// <param name="IsStale">Whether the app was busy and this is an earlier read.</param>
public sealed record AppStateResult(AppStateDto State, DateTime CapturedAtUtc, bool IsStale);
