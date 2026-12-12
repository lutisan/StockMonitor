using System.ComponentModel;
using ModelContextProtocol.Server;
using StockMonitor.Mcp.Dtos;

namespace StockMonitor.Mcp.Tools;

/// <summary>MCP tool listing dividend payments with yearly totals.</summary>
/// <param name="snapshots">Source of consistent portfolio snapshots.</param>
[McpServerToolType]
internal sealed class DividendTools(PortfolioSnapshotService snapshots)
{
    /// <summary>Lists dividend records.</summary>
    /// <param name="ticker">Optional ticker filter.</param>
    /// <param name="year">Optional calendar year of the payment date.</param>
    /// <param name="from">First day to include.</param>
    /// <param name="to">Last day to include.</param>
    /// <param name="includeTaxAdjustments">Whether to include standalone withholding-tax adjustments.</param>
    /// <param name="limit">Maximum number of records.</param>
    /// <param name="offset">Number of matching records to skip.</param>
    /// <param name="cancellationToken">Cancelled when the client abandons the request.</param>
    /// <returns>One page of dividend records, newest first, with yearly totals over all matching records.</returns>
    [McpServerTool(
        Name = "list_dividends",
        Title = "Dividends",
        ReadOnly = true,
        Destructive = false,
        Idempotent = true,
        OpenWorld = false,
        UseStructuredContent = true)]
    [Description(
        "Lists dividend payments, newest first: gross amount, withholding tax and net amount in the broker account " +
        "currency (EUR, '*Eur') and in the base currency ('*Base'), the tax rate applied, the dividend per share in " +
        "its declared currency, and the estimated annualized yield on the lot's cost. Spin-off cash distributions are " +
        "included and flagged isSpinoff; standalone withholding-tax corrections are flagged isTaxAdjustment. " +
        "source 'XTB Report' is a payment booked by the broker, dated by its booking day; source 'Yahoo API' is a " +
        "dividend the app added from Yahoo Finance where the broker report has no payment yet (for example paid after " +
        "the report, or a manually added lot), dated by its ex-dividend day. The two never describe the same payment. " +
        "yearTotals sums gross, tax and net per calendar year over every record matching the filters, not only the " +
        "returned page, so use it for questions like 'net dividends in 2025'. Paged: if totalCount is larger than " +
        "offset + returnedCount, call again with a higher offset.")]
    public async Task<DividendListResult> ListDividendsAsync(
        [Description(
            "Only dividends of this instrument. Matches the broker ticker (AAPL.US) or the ticker without its " +
            "exchange suffix (AAPL), ignoring case.")]
        string? ticker = null,
        [Description("Only dividends paid in this calendar year, for example 2025.")] int? year = null,
        [Description("First payment day to include, yyyy-MM-dd.")] string? from = null,
        [Description("Last payment day to include, yyyy-MM-dd.")] string? to = null,
        [Description("Set to false to leave out standalone withholding-tax adjustments.")] bool includeTaxAdjustments = true,
        [Description("Maximum number of records to return, 1 to 5000.")] int limit = ToolArguments.DefaultLimit,
        [Description("Number of matching records to skip, for paging.")] int offset = 0,
        CancellationToken cancellationToken = default)
    {
        PortfolioSnapshot snapshot = await snapshots.GetSnapshotAsync(cancellationToken).ConfigureAwait(false);
        return Query(snapshot, ticker, year, from, to, includeTaxAdjustments, limit, offset);
    }

    /// <summary>Applies the <c>list_dividends</c> arguments to a snapshot.</summary>
    /// <param name="snapshot">Portfolio data.</param>
    /// <param name="ticker">Optional ticker filter, see <see cref="ToolArguments.MatchesTicker"/>.</param>
    /// <param name="year">Optional calendar year of the payment date.</param>
    /// <param name="from">First payment day to include, <c>yyyy-MM-dd</c>.</param>
    /// <param name="to">Last payment day to include, <c>yyyy-MM-dd</c>.</param>
    /// <param name="includeTaxAdjustments">Whether to include standalone withholding-tax adjustments.</param>
    /// <param name="limit">Maximum number of records.</param>
    /// <param name="offset">Number of matching records to skip.</param>
    /// <returns>The result.</returns>
    /// <exception cref="ModelContextProtocol.McpException">An argument is invalid.</exception>
    internal static DividendListResult Query(
        PortfolioSnapshot snapshot,
        string? ticker,
        int? year,
        string? from,
        string? to,
        bool includeTaxAdjustments,
        int limit,
        int offset)
    {
        DateRange range = ToolArguments.ParseDateRange(from, to);
        Paging paging = Paging.Create(limit, offset);

        List<DividendDto> matching = snapshot.Dividends
            .Where(d => ToolArguments.MatchesTicker(ticker, d.Ticker))
            .Where(d => year is null || d.PayDate.Year == year)
            .Where(d => range.Contains(d.PayDate))
            .Where(d => includeTaxAdjustments || !d.IsTaxAdjustment)
            .ToList();

        // Same grouping and rounding as the app's yearly dividends chart, plus gross amounts and record counts.
        List<DividendYearTotalDto> yearTotals = matching
            .GroupBy(d => d.PayDate.Year)
            .OrderBy(g => g.Key)
            .Select(g => new DividendYearTotalDto(
                g.Key,
                Math.Round(g.Sum(d => d.GrossAmountBase), 2),
                Math.Round(g.Sum(d => d.WithholdingTaxBase), 2),
                Math.Round(g.Sum(d => d.NetAmountBase), 2),
                g.Count()))
            .ToList();

        IReadOnlyList<DividendDto> page = paging.Apply(matching);
        return new DividendListResult(
            snapshot.AppState.File,
            snapshot.AppState.BaseCurrency,
            snapshot.CapturedAtUtc,
            snapshot.IsStale,
            yearTotals,
            matching.Count,
            paging.Offset,
            page.Count,
            page);
    }
}
