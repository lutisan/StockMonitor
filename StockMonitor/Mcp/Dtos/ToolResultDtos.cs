namespace StockMonitor.Mcp.Dtos;

/// <summary>
/// Envelope returned by the list tools: one page of <typeparamref name="T"/> items plus the context an AI assistant needs to
/// interpret them (opened file, base currency, capture time) and to page through the rest.
/// </summary>
/// <typeparam name="T">Item type.</typeparam>
/// <param name="File">Full path of the opened portfolio file, or <see langword="null"/> for an unsaved document.</param>
/// <param name="BaseCurrency">Currency of every <c>*Base</c> amount.</param>
/// <param name="CapturedAtUtc">When the data was read from the app (UTC).</param>
/// <param name="IsStale">Whether the app was busy and this is an earlier read.</param>
/// <param name="TotalCount">Number of items matching the filters, before paging.</param>
/// <param name="Offset">Index of the first returned item within the matching items.</param>
/// <param name="ReturnedCount">Number of items in <paramref name="Items"/>.</param>
/// <param name="Items">The requested page.</param>
public sealed record ListResult<T>(
    string? File,
    string BaseCurrency,
    DateTime CapturedAtUtc,
    bool IsStale,
    int TotalCount,
    int Offset,
    int ReturnedCount,
    IReadOnlyList<T> Items);

/// <summary>Result of the <c>get_portfolio</c> tool.</summary>
/// <param name="File">Full path of the opened portfolio file, or <see langword="null"/> for an unsaved document.</param>
/// <param name="BaseCurrency">Currency of every <c>*Base</c> amount.</param>
/// <param name="CapturedAtUtc">When the data was read from the app (UTC).</param>
/// <param name="IsStale">Whether the app was busy and this is an earlier read.</param>
/// <param name="Summary">Portfolio-wide totals; not affected by the lot filters.</param>
/// <param name="AllocationByTicker">Open market value by ticker, largest first; not affected by the lot filters.</param>
/// <param name="AllocationByCountry">Open market value by country, largest first; not affected by the lot filters.</param>
/// <param name="AllocationByCurrency">Open market value by trading currency, largest first; not affected by the lot filters.</param>
/// <param name="TotalLotCount">Number of lots matching the filters, before paging.</param>
/// <param name="Offset">Index of the first returned lot within the matching lots.</param>
/// <param name="ReturnedLotCount">Number of lots in <paramref name="Lots"/>.</param>
/// <param name="Lots">The requested page of lots; empty when lots were not requested.</param>
public sealed record PortfolioResult(
    string? File,
    string BaseCurrency,
    DateTime CapturedAtUtc,
    bool IsStale,
    PortfolioSummaryDto Summary,
    IReadOnlyList<AllocationSliceDto> AllocationByTicker,
    IReadOnlyList<AllocationSliceDto> AllocationByCountry,
    IReadOnlyList<AllocationSliceDto> AllocationByCurrency,
    int TotalLotCount,
    int Offset,
    int ReturnedLotCount,
    IReadOnlyList<LotDto> Lots);

/// <summary>Result of the <c>get_portfolio_history</c> tool.</summary>
/// <param name="File">Full path of the opened portfolio file, or <see langword="null"/> for an unsaved document.</param>
/// <param name="BaseCurrency">Currency of every <c>*Base</c> amount.</param>
/// <param name="CapturedAtUtc">When the data was read from the app (UTC).</param>
/// <param name="IsStale">Whether the app was busy and this is an earlier read.</param>
/// <param name="Interval"><c>daily</c>, <c>weekly</c>, or <c>monthly</c>.</param>
/// <param name="TotalCount">Number of points in the range at this interval, before paging.</param>
/// <param name="Offset">Index of the first returned point.</param>
/// <param name="ReturnedCount">Number of points in <paramref name="Items"/>.</param>
/// <param name="Items">History points, oldest first.</param>
public sealed record PortfolioHistoryResult(
    string? File,
    string BaseCurrency,
    DateTime CapturedAtUtc,
    bool IsStale,
    string Interval,
    int TotalCount,
    int Offset,
    int ReturnedCount,
    IReadOnlyList<HistoryPointDto> Items);

/// <summary>Dividend totals for one calendar year, in the base currency.</summary>
/// <param name="Year">Calendar year of the payment date.</param>
/// <param name="GrossBase">Dividends before withholding tax.</param>
/// <param name="WithholdingTaxBase">Withholding tax.</param>
/// <param name="NetBase">Dividends after withholding tax.</param>
/// <param name="Count">Number of records in the year.</param>
public sealed record DividendYearTotalDto(int Year, decimal GrossBase, decimal WithholdingTaxBase, decimal NetBase, int Count);

/// <summary>Result of the <c>list_dividends</c> tool.</summary>
/// <param name="File">Full path of the opened portfolio file, or <see langword="null"/> for an unsaved document.</param>
/// <param name="BaseCurrency">Currency of every <c>*Base</c> amount.</param>
/// <param name="CapturedAtUtc">When the data was read from the app (UTC).</param>
/// <param name="IsStale">Whether the app was busy and this is an earlier read.</param>
/// <param name="YearTotals">Totals per year over all records matching the filters (not only the returned page), oldest first.</param>
/// <param name="TotalCount">Number of records matching the filters, before paging.</param>
/// <param name="Offset">Index of the first returned record.</param>
/// <param name="ReturnedCount">Number of records in <paramref name="Items"/>.</param>
/// <param name="Items">Dividend records, newest first.</param>
public sealed record DividendListResult(
    string? File,
    string BaseCurrency,
    DateTime CapturedAtUtc,
    bool IsStale,
    IReadOnlyList<DividendYearTotalDto> YearTotals,
    int TotalCount,
    int Offset,
    int ReturnedCount,
    IReadOnlyList<DividendDto> Items);

/// <summary>Result of the <c>resolve_ticker</c> tool: how StockMonitor maps a broker ticker.</summary>
/// <param name="Ticker">The broker ticker as stored in the mapping, or the argument trimmed when there is no mapping.</param>
/// <param name="YahooSymbol">Yahoo Finance symbol used for prices.</param>
/// <param name="CountryCode">ISO country code used for withholding tax.</param>
/// <param name="Currency">Trading currency.</param>
/// <param name="Category">Instrument category.</param>
/// <param name="Source"><c>mapping</c> if the portfolio has a stored mapping for the ticker, otherwise <c>inferred</c> from its exchange suffix.</param>
public sealed record ResolvedTickerDto(
    string Ticker,
    string YahooSymbol,
    string CountryCode,
    string Currency,
    string Category,
    string Source);
