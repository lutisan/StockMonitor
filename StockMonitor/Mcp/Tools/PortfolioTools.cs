using System.ComponentModel;
using System.Globalization;
using ModelContextProtocol.Server;
using StockMonitor.Mcp.Dtos;

namespace StockMonitor.Mcp.Tools;

/// <summary>MCP tools returning the open portfolio's positions, totals, allocations, and value history.</summary>
/// <param name="snapshots">Source of consistent portfolio snapshots.</param>
[McpServerToolType]
internal sealed class PortfolioTools(PortfolioSnapshotService snapshots)
{
    /// <summary>Accepted values of the <c>status</c> argument of <c>get_portfolio</c>.</summary>
    internal static readonly string[] StatusValues = ["all", "open", "closed"];

    /// <summary>Accepted values of the <c>interval</c> argument of <c>get_portfolio_history</c>.</summary>
    internal static readonly string[] IntervalValues = ["daily", "weekly", "monthly"];

    /// <summary>Returns the summary, allocations, and lots of the open portfolio.</summary>
    /// <param name="status">Which lots to return.</param>
    /// <param name="ticker">Optional ticker filter for the lots.</param>
    /// <param name="includeLots">Whether to return lots at all.</param>
    /// <param name="limit">Maximum number of lots.</param>
    /// <param name="offset">Number of matching lots to skip.</param>
    /// <param name="cancellationToken">Cancelled when the client abandons the request.</param>
    /// <returns>The portfolio.</returns>
    [McpServerTool(
        Name = "get_portfolio",
        Title = "Portfolio summary and positions",
        ReadOnly = true,
        Destructive = false,
        Idempotent = true,
        OpenWorld = false,
        UseStructuredContent = true)]
    [Description(
        "Returns the portfolio open in StockMonitor: summary totals (invested, market value, unrealized and realized " +
        "capital profit, dividends, withholding tax, interest, deposits, overall profit and return), the complete " +
        "allocation of open positions by ticker, country and trading currency, and the position lots, open and closed, " +
        "ordered by company name then open date. Each lot has amounts in its trading currency ('Native') and in the " +
        "base currency ('Base'). The status and ticker filters apply to the lots only; summary and allocations always " +
        "cover the whole portfolio. Lots are paged: if totalLotCount is larger than offset + returnedLotCount, call " +
        "again with a higher offset.")]
    public async Task<PortfolioResult> GetPortfolioAsync(
        [Description("Which lots to return: all, open, or closed.")] string status = "all",
        [Description(
            "Only lots of this instrument. Matches the broker ticker (AAPL.US), the ticker without its exchange " +
            "suffix (AAPL), or the Yahoo symbol, ignoring case.")]
        string? ticker = null,
        [Description("Set to false to get only the summary and allocations, without lots.")] bool includeLots = true,
        [Description("Maximum number of lots to return, 1 to 5000.")] int limit = ToolArguments.DefaultLimit,
        [Description("Number of matching lots to skip, for paging.")] int offset = 0,
        CancellationToken cancellationToken = default)
    {
        PortfolioSnapshot snapshot = await snapshots.GetSnapshotAsync(cancellationToken).ConfigureAwait(false);
        return QueryPortfolio(snapshot, status, ticker, includeLots, limit, offset);
    }

    /// <summary>Returns the portfolio value curve.</summary>
    /// <param name="from">First day to include.</param>
    /// <param name="to">Last day to include.</param>
    /// <param name="interval">Point spacing.</param>
    /// <param name="limit">Maximum number of points.</param>
    /// <param name="offset">Number of points to skip.</param>
    /// <param name="cancellationToken">Cancelled when the client abandons the request.</param>
    /// <returns>The history.</returns>
    [McpServerTool(
        Name = "get_portfolio_history",
        Title = "Portfolio value history",
        ReadOnly = true,
        Destructive = false,
        Idempotent = true,
        OpenWorld = false,
        UseStructuredContent = true)]
    [Description(
        "Returns the portfolio's daily value curve, the data behind the app's history chart, oldest first. Each point " +
        "has, in the base currency: cumulative deposits, invested capital, market value of holdings, realized capital " +
        "profit, cumulative net dividends and net interest, total portfolio value, and total profit, plus total return " +
        "in percent. For ranges longer than a few months use interval weekly or monthly, which keep the last point of " +
        "each week (Monday to Sunday) or calendar month. Paged: if totalCount is larger than offset + returnedCount, " +
        "call again with a higher offset.")]
    public async Task<PortfolioHistoryResult> GetPortfolioHistoryAsync(
        [Description("First day to include, yyyy-MM-dd. Omit to start at the beginning.")] string? from = null,
        [Description("Last day to include, yyyy-MM-dd. Omit to end at the latest point.")] string? to = null,
        [Description("daily, weekly, or monthly.")] string interval = "daily",
        [Description("Maximum number of points to return, 1 to 5000.")] int limit = ToolArguments.DefaultLimit,
        [Description("Number of points to skip, for paging.")] int offset = 0,
        CancellationToken cancellationToken = default)
    {
        PortfolioSnapshot snapshot = await snapshots.GetSnapshotAsync(cancellationToken).ConfigureAwait(false);
        return QueryHistory(snapshot, from, to, interval, limit, offset);
    }

    /// <summary>Applies the <c>get_portfolio</c> arguments to a snapshot.</summary>
    /// <param name="snapshot">Portfolio data.</param>
    /// <param name="status">all, open, or closed; empty means all.</param>
    /// <param name="ticker">Optional ticker filter, see <see cref="ToolArguments.MatchesTicker"/>.</param>
    /// <param name="includeLots">Whether to return lots.</param>
    /// <param name="limit">Maximum number of lots.</param>
    /// <param name="offset">Number of matching lots to skip.</param>
    /// <returns>The result.</returns>
    /// <exception cref="ModelContextProtocol.McpException">An argument is invalid.</exception>
    internal static PortfolioResult QueryPortfolio(
        PortfolioSnapshot snapshot,
        string? status,
        string? ticker,
        bool includeLots,
        int limit,
        int offset)
    {
        string statusValue = ToolArguments.ParseChoice(status, "status", StatusValues) ?? "all";
        Paging paging = Paging.Create(limit, offset);

        List<LotDto> matching = snapshot.Lots
            .Where(l => statusValue == "all" || l.Status.Equals(statusValue, StringComparison.OrdinalIgnoreCase))
            .Where(l => ToolArguments.MatchesTicker(ticker, l.Ticker, l.YahooSymbol))
            .ToList();
        IReadOnlyList<LotDto> page = includeLots ? paging.Apply(matching) : [];

        return new PortfolioResult(
            snapshot.AppState.File,
            snapshot.AppState.BaseCurrency,
            snapshot.CapturedAtUtc,
            snapshot.IsStale,
            snapshot.Summary,
            snapshot.AllocationByTicker,
            snapshot.AllocationByCountry,
            snapshot.AllocationByCurrency,
            matching.Count,
            paging.Offset,
            page.Count,
            page);
    }

    /// <summary>Applies the <c>get_portfolio_history</c> arguments to a snapshot.</summary>
    /// <param name="snapshot">Portfolio data.</param>
    /// <param name="from">First day to include, <c>yyyy-MM-dd</c>.</param>
    /// <param name="to">Last day to include, <c>yyyy-MM-dd</c>.</param>
    /// <param name="interval">daily, weekly, or monthly; empty means daily.</param>
    /// <param name="limit">Maximum number of points.</param>
    /// <param name="offset">Number of points to skip.</param>
    /// <returns>The result.</returns>
    /// <exception cref="ModelContextProtocol.McpException">An argument is invalid.</exception>
    internal static PortfolioHistoryResult QueryHistory(
        PortfolioSnapshot snapshot,
        string? from,
        string? to,
        string? interval,
        int limit,
        int offset)
    {
        DateRange range = ToolArguments.ParseDateRange(from, to);
        string intervalValue = ToolArguments.ParseChoice(interval, "interval", IntervalValues) ?? "daily";
        Paging paging = Paging.Create(limit, offset);

        List<HistoryPointDto> points = Downsample(snapshot.History.Where(p => range.Contains(p.Date)), intervalValue);
        IReadOnlyList<HistoryPointDto> page = paging.Apply(points);

        return new PortfolioHistoryResult(
            snapshot.AppState.File,
            snapshot.AppState.BaseCurrency,
            snapshot.CapturedAtUtc,
            snapshot.IsStale,
            intervalValue,
            points.Count,
            paging.Offset,
            page.Count,
            page);
    }

    /// <summary>
    /// Reduces a daily curve to one point per ISO week (<c>weekly</c>) or calendar month (<c>monthly</c>), keeping the
    /// last point of each period, so the value at the end of each period is exact.
    /// </summary>
    /// <param name="points">Points ordered oldest first.</param>
    /// <param name="interval">daily, weekly, or monthly.</param>
    /// <returns>The reduced points, oldest first.</returns>
    internal static List<HistoryPointDto> Downsample(IEnumerable<HistoryPointDto> points, string interval)
    {
        Func<DateOnly, (int Year, int Period)>? periodOf = interval switch
        {
            "weekly" => date =>
            {
                DateTime day = date.ToDateTime(TimeOnly.MinValue);
                return (ISOWeek.GetYear(day), ISOWeek.GetWeekOfYear(day));
            },
            "monthly" => date => (date.Year, date.Month),
            _ => null
        };

        if (periodOf is null)
        {
            return points.ToList();
        }

        List<HistoryPointDto> result = [];
        foreach (HistoryPointDto point in points)
        {
            if (result.Count > 0 && periodOf(result[^1].Date) == periodOf(point.Date))
            {
                result[^1] = point;
            }
            else
            {
                result.Add(point);
            }
        }

        return result;
    }
}
