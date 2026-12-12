using StockMonitor.Mcp.Dtos;

namespace StockMonitor.Mcp;

/// <summary>
/// Immutable copy of everything the MCP tools can return, captured in one consistent read of the open portfolio.
/// Safe to use from any thread.
/// </summary>
/// <param name="AppState">State of the app at capture time.</param>
/// <param name="Summary">Portfolio-wide totals.</param>
/// <param name="AllocationByTicker">Open market value by ticker, largest first.</param>
/// <param name="AllocationByCountry">Open market value by country, largest first.</param>
/// <param name="AllocationByCurrency">Open market value by trading currency, largest first.</param>
/// <param name="Lots">All lots, open and closed, ordered by company name then open date.</param>
/// <param name="CashOperations">All imported cash operations, newest first.</param>
/// <param name="TaxRules">Withholding-tax rules, ordered by country code.</param>
/// <param name="TickerMappings">Ticker mappings, ordered by ticker.</param>
/// <param name="History">Daily portfolio curve, oldest first.</param>
/// <param name="Dividends">Dividend records, newest first.</param>
public sealed record PortfolioSnapshot(
    AppStateDto AppState,
    PortfolioSummaryDto Summary,
    IReadOnlyList<AllocationSliceDto> AllocationByTicker,
    IReadOnlyList<AllocationSliceDto> AllocationByCountry,
    IReadOnlyList<AllocationSliceDto> AllocationByCurrency,
    IReadOnlyList<LotDto> Lots,
    IReadOnlyList<CashOperationDto> CashOperations,
    IReadOnlyList<TaxRuleDto> TaxRules,
    IReadOnlyList<TickerMappingDto> TickerMappings,
    IReadOnlyList<HistoryPointDto> History,
    IReadOnlyList<DividendDto> Dividends)
{
    /// <summary>Gets when the snapshot was captured (UTC).</summary>
    public DateTime CapturedAtUtc { get; init; }

    /// <summary>
    /// Gets a value indicating whether this is an earlier snapshot returned because the app was busy
    /// (recalculating, syncing, importing, or waiting for input) and a fresh read timed out.
    /// </summary>
    public bool IsStale { get; init; }
}
