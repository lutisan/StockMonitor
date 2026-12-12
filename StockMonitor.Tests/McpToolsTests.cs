using ModelContextProtocol;
using StockMonitor.Mcp;
using StockMonitor.Mcp.Dtos;
using StockMonitor.Mcp.Tools;
using StockMonitor.Models;

namespace StockMonitor.Tests;

/// <summary>
/// Unit tests for the filtering, paging, and downsampling behind the MCP tools, run directly against snapshots built
/// from <see cref="McpTestData"/>.
/// </summary>
public sealed class McpToolsTests
{
    private static readonly DateTime CapturedAt = new(2025, 11, 3, 12, 0, 0, DateTimeKind.Utc);

    private static PortfolioSnapshot Snapshot(Action<PortfolioDocument>? change = null)
    {
        PortfolioDocument doc = McpTestData.CreateDocument();
        change?.Invoke(doc);
        return PortfolioSnapshotBuilder.Build(McpTestData.CreateContext(doc), CapturedAt, "1.2.3");
    }

    private static HistoryPointDto Point(DateOnly date, decimal value) =>
        new(date, 0m, 0m, 0m, 0m, 0m, 0m, value, 0m, 0m);

    /// <summary>Creates one history point per day, valued by its index, from <paramref name="first"/> to <paramref name="last"/>.</summary>
    private static List<HistoryPointDto> DailyPoints(DateOnly first, DateOnly last)
    {
        List<HistoryPointDto> points = [];
        for (DateOnly day = first; day <= last; day = day.AddDays(1))
        {
            points.Add(Point(day, points.Count));
        }

        return points;
    }

    // ---- shared arguments -------------------------------------------------------------------------------------------

    /// <summary>Verifies the ticker filter matches full tickers, tickers without the exchange suffix, and Yahoo symbols.</summary>
    /// <param name="filter">Filter sent by the client.</param>
    /// <param name="ticker">Record ticker.</param>
    /// <param name="yahooSymbol">Record Yahoo symbol.</param>
    /// <param name="expected">Whether it should match.</param>
    [Theory]
    [InlineData(null, "AAPL.US", null, true)]
    [InlineData("", "AAPL.US", null, true)]
    [InlineData("AAPL.US", "AAPL.US", null, true)]
    [InlineData("aapl.us", "AAPL.US", null, true)]
    [InlineData("AAPL", "AAPL.US", null, true)]
    [InlineData(" aapl ", "AAPL.US", null, true)]
    [InlineData("AAPL", "AAPL", null, true)]
    [InlineData("BRK.B", "BRK.B.US", null, true)]
    [InlineData("CEZ.PR", "CEZ.CZ", "CEZ.PR", true)]
    [InlineData("AAPL", "AAPLX.US", null, false)]
    [InlineData("AAP", "AAPL.US", null, false)]
    [InlineData("MSFT", "AAPL.US", "AAPL", false)]
    [InlineData("AAPL", "", null, false)]
    public void MatchesTicker_AcceptsCommonSpellings(string? filter, string ticker, string? yahooSymbol, bool expected)
    {
        Assert.Equal(expected, ToolArguments.MatchesTicker(filter, ticker, yahooSymbol));
    }

    /// <summary>Verifies limits above the maximum are reduced to it rather than rejected.</summary>
    [Fact]
    public void Paging_ClampsLimitToMaximum()
    {
        Paging paging = Paging.Create(100_000, 7);

        Assert.Equal(ToolArguments.MaxLimit, paging.Limit);
        Assert.Equal(7, paging.Offset);
    }

    /// <summary>Verifies a non-positive limit or negative offset is a tool error that says what is valid.</summary>
    /// <param name="limit">Requested limit.</param>
    /// <param name="offset">Requested offset.</param>
    /// <param name="expectedText">Text the error must contain.</param>
    [Theory]
    [InlineData(0, 0, "between 1 and 5000")]
    [InlineData(-5, 0, "between 1 and 5000")]
    [InlineData(10, -1, "0 or greater")]
    public void Paging_RejectsInvalidArguments(int limit, int offset, string expectedText)
    {
        McpException ex = Assert.Throws<McpException>(() => Paging.Create(limit, offset));

        Assert.Contains(expectedText, ex.Message);
    }

    /// <summary>Verifies an offset past the end returns an empty page but still reports the total.</summary>
    [Fact]
    public void Paging_OffsetPastEnd_ReturnsEmptyPageWithTotal()
    {
        ListResult<CashOperationDto> result = CashTools.Query(Snapshot(), null, null, null, null, limit: 10, offset: 50);

        Assert.Equal(3, result.TotalCount);
        Assert.Equal(50, result.Offset);
        Assert.Equal(0, result.ReturnedCount);
        Assert.Empty(result.Items);
    }

    /// <summary>Verifies dates must be yyyy-MM-dd and form a valid range.</summary>
    /// <param name="from">from argument.</param>
    /// <param name="to">to argument.</param>
    /// <param name="expectedText">Text the error must contain.</param>
    [Theory]
    [InlineData("2025-13-01", null, "from must be a date in yyyy-MM-dd format")]
    [InlineData("01/02/2025", null, "from must be a date in yyyy-MM-dd format")]
    [InlineData(null, "yesterday", "to must be a date in yyyy-MM-dd format")]
    [InlineData("2025-03-01", "2025-02-01", "from must be on or before to")]
    public void DateRange_RejectsInvalidArguments(string? from, string? to, string expectedText)
    {
        McpException ex = Assert.Throws<McpException>(() => ToolArguments.ParseDateRange(from, to));

        Assert.Contains(expectedText, ex.Message);
    }

    // ---- get_portfolio ----------------------------------------------------------------------------------------------

    /// <summary>Verifies the status filter, its case-insensitivity, and the default of all lots.</summary>
    /// <param name="status">status argument.</param>
    /// <param name="expectedTickers">Expected lot tickers in output order.</param>
    [Theory]
    [InlineData(null, new[] { "AAPL.US", "CEZ.CZ", "SXR8.DE" })]
    [InlineData("all", new[] { "AAPL.US", "CEZ.CZ", "SXR8.DE" })]
    [InlineData("open", new[] { "AAPL.US", "SXR8.DE" })]
    [InlineData("OPEN", new[] { "AAPL.US", "SXR8.DE" })]
    [InlineData("closed", new[] { "CEZ.CZ" })]
    public void GetPortfolio_FiltersByStatus(string? status, string[] expectedTickers)
    {
        PortfolioResult result = PortfolioTools.QueryPortfolio(Snapshot(), status, null, true, 500, 0);

        Assert.Equal(expectedTickers, result.Lots.Select(l => l.Ticker));
        Assert.Equal(expectedTickers.Length, result.TotalLotCount);
        Assert.Equal(expectedTickers.Length, result.ReturnedLotCount);
    }

    /// <summary>Verifies an unknown status is a tool error listing the valid values.</summary>
    [Fact]
    public void GetPortfolio_UnknownStatus_ListsValidValues()
    {
        McpException ex = Assert.Throws<McpException>(
            () => PortfolioTools.QueryPortfolio(Snapshot(), "pending", null, true, 500, 0));

        Assert.Contains("all, open, closed", ex.Message);
    }

    /// <summary>Verifies the ticker filter narrows the lots but never the portfolio-wide summary and allocations.</summary>
    [Fact]
    public void GetPortfolio_TickerFilter_KeepsSummaryAndAllocationsWhole()
    {
        PortfolioSnapshot snapshot = Snapshot();

        PortfolioResult result = PortfolioTools.QueryPortfolio(snapshot, "all", "aapl", true, 500, 0);

        LotDto lot = Assert.Single(result.Lots);
        Assert.Equal("AAPL.US", lot.Ticker);
        Assert.Equal(1, result.TotalLotCount);
        Assert.Same(snapshot.Summary, result.Summary);
        Assert.Equal(2, result.Summary.OpenLotsCount);
        Assert.Equal(2, result.AllocationByTicker.Count);
        Assert.Equal("EUR", result.BaseCurrency);
        Assert.Equal(@"C:\data\portfolio.json", result.File);
        Assert.Equal(CapturedAt, result.CapturedAtUtc);
        Assert.False(result.IsStale);
    }

    /// <summary>Verifies includeLots=false omits lots but still counts the matching ones.</summary>
    [Fact]
    public void GetPortfolio_WithoutLots_ReturnsCountOnly()
    {
        PortfolioResult result = PortfolioTools.QueryPortfolio(Snapshot(), "open", null, false, 500, 0);

        Assert.Empty(result.Lots);
        Assert.Equal(0, result.ReturnedLotCount);
        Assert.Equal(2, result.TotalLotCount);
    }

    /// <summary>Verifies lots are paged in their stable order.</summary>
    [Fact]
    public void GetPortfolio_PagesLots()
    {
        PortfolioResult result = PortfolioTools.QueryPortfolio(Snapshot(), "all", null, true, limit: 2, offset: 1);

        Assert.Equal(new[] { "CEZ.CZ", "SXR8.DE" }, result.Lots.Select(l => l.Ticker));
        Assert.Equal(3, result.TotalLotCount);
        Assert.Equal(1, result.Offset);
        Assert.Equal(2, result.ReturnedLotCount);
    }

    // ---- get_portfolio_history --------------------------------------------------------------------------------------

    /// <summary>
    /// Verifies weekly downsampling keeps the last point of each ISO week (Monday to Sunday), including the week that
    /// starts on 30 December 2024 and belongs to ISO year 2025.
    /// </summary>
    [Fact]
    public void Downsample_Weekly_KeepsLastPointOfEachIsoWeek()
    {
        List<HistoryPointDto> daily = DailyPoints(new DateOnly(2024, 12, 28), new DateOnly(2025, 1, 14));

        List<HistoryPointDto> weekly = PortfolioTools.Downsample(daily, "weekly");

        Assert.Equal(
            new[] { new DateOnly(2024, 12, 29), new DateOnly(2025, 1, 5), new DateOnly(2025, 1, 12), new DateOnly(2025, 1, 14) },
            weekly.Select(p => p.Date));
        Assert.Equal(daily.Single(p => p.Date == new DateOnly(2025, 1, 5)), weekly[1]);
    }

    /// <summary>Verifies monthly downsampling keeps the last point of each calendar month.</summary>
    [Fact]
    public void Downsample_Monthly_KeepsLastPointOfEachMonth()
    {
        List<HistoryPointDto> daily = DailyPoints(new DateOnly(2024, 12, 28), new DateOnly(2025, 2, 3));

        List<HistoryPointDto> monthly = PortfolioTools.Downsample(daily, "monthly");

        Assert.Equal(
            new[] { new DateOnly(2024, 12, 31), new DateOnly(2025, 1, 31), new DateOnly(2025, 2, 3) },
            monthly.Select(p => p.Date));
    }

    /// <summary>Verifies the date range is applied before downsampling and both ends are inclusive.</summary>
    [Fact]
    public void GetPortfolioHistory_FiltersRangeThenDownsamples()
    {
        PortfolioSnapshot snapshot = Snapshot() with
        {
            History = DailyPoints(new DateOnly(2025, 1, 1), new DateOnly(2025, 3, 31))
        };

        PortfolioHistoryResult daily = PortfolioTools.QueryHistory(snapshot, "2025-02-10", "2025-02-12", null, 500, 0);
        PortfolioHistoryResult monthly = PortfolioTools.QueryHistory(snapshot, "2025-01-15", "2025-03-10", "Monthly", 500, 0);

        Assert.Equal("daily", daily.Interval);
        Assert.Equal(
            new[] { new DateOnly(2025, 2, 10), new DateOnly(2025, 2, 11), new DateOnly(2025, 2, 12) },
            daily.Items.Select(p => p.Date));
        Assert.Equal("monthly", monthly.Interval);
        Assert.Equal(
            new[] { new DateOnly(2025, 1, 31), new DateOnly(2025, 2, 28), new DateOnly(2025, 3, 10) },
            monthly.Items.Select(p => p.Date));
        Assert.Equal(3, monthly.TotalCount);
    }

    /// <summary>Verifies history is paged and an unknown interval lists the valid values.</summary>
    [Fact]
    public void GetPortfolioHistory_PagesAndValidatesInterval()
    {
        PortfolioSnapshot snapshot = Snapshot() with
        {
            History = DailyPoints(new DateOnly(2025, 1, 1), new DateOnly(2025, 1, 10))
        };

        PortfolioHistoryResult page = PortfolioTools.QueryHistory(snapshot, null, null, "daily", limit: 3, offset: 8);
        McpException ex = Assert.Throws<McpException>(
            () => PortfolioTools.QueryHistory(snapshot, null, null, "hourly", 500, 0));

        Assert.Equal(10, page.TotalCount);
        Assert.Equal(2, page.ReturnedCount);
        Assert.Equal(new DateOnly(2025, 1, 9), page.Items[0].Date);
        Assert.Contains("daily, weekly, monthly", ex.Message);
    }

    // ---- list_cash_operations ---------------------------------------------------------------------------------------

    /// <summary>Verifies the type filter ignores case and that the result stays newest first.</summary>
    [Fact]
    public void ListCashOperations_FiltersByTypeIgnoringCase()
    {
        ListResult<CashOperationDto> deposits = CashTools.Query(Snapshot(), "deposit", null, null, null, 500, 0);
        ListResult<CashOperationDto> all = CashTools.Query(Snapshot(), null, null, null, null, 500, 0);

        CashOperationDto deposit = Assert.Single(deposits.Items);
        Assert.Equal("Deposit", deposit.Type);
        Assert.Equal(new[] { "3", "2", "1" }, all.Items.Select(c => c.OperationId));
        Assert.Equal("EUR", all.BaseCurrency);
    }

    /// <summary>Verifies an unknown type is a tool error listing every <see cref="CashOperationType"/>.</summary>
    [Fact]
    public void ListCashOperations_UnknownType_ListsEveryOperationType()
    {
        McpException ex = Assert.Throws<McpException>(
            () => CashTools.Query(Snapshot(), "Bonus", null, null, null, 500, 0));

        Assert.All(Enum.GetNames<CashOperationType>(), name => Assert.Contains(name, ex.Message));
    }

    /// <summary>Verifies the type parameter's description names every operation type, so the client can pick one.</summary>
    [Fact]
    public void ListCashOperations_TypeDescription_NamesEveryOperationType()
    {
        Assert.All(Enum.GetNames<CashOperationType>(), name => Assert.Contains(name, CashTools.TypeDescription));
    }

    /// <summary>Verifies date and ticker filters, with both date ends inclusive.</summary>
    [Fact]
    public void ListCashOperations_FiltersByDateAndTicker()
    {
        PortfolioSnapshot snapshot = Snapshot(doc => doc.CashFlows.Add(new AccountCashFlowRecord
        {
            OperationId = "4",
            OperationType = CashOperationType.Dividend,
            Ticker = "AAPL.US",
            TimeUtc = new DateTime(2025, 6, 1, 9, 0, 0, DateTimeKind.Utc),
            AmountEur = 12m,
            AmountBase = 12m
        }));

        ListResult<CashOperationDto> in2025 = CashTools.Query(snapshot, null, null, "2025-01-01", null, 500, 0);
        ListResult<CashOperationDto> singleDay = CashTools.Query(snapshot, null, null, "2025-06-01", "2025-06-01", 500, 0);
        ListResult<CashOperationDto> apple = CashTools.Query(snapshot, null, "AAPL", null, null, 500, 0);

        Assert.Equal(new[] { "4", "3", "2" }, in2025.Items.Select(c => c.OperationId));
        Assert.Equal("4", Assert.Single(singleDay.Items).OperationId);
        Assert.Equal("4", Assert.Single(apple.Items).OperationId);
    }

    // ---- list_tax_rules / list_ticker_mappings / resolve_ticker ----------------------------------------------------

    /// <summary>Verifies tax rules are filtered by country code ignoring case, and an unknown country returns nothing.</summary>
    [Fact]
    public void ListTaxRules_FiltersByCountryCode()
    {
        ListResult<TaxRuleDto> all = ReferenceDataTools.QueryTaxRules(Snapshot(), null, 500, 0);
        ListResult<TaxRuleDto> us = ReferenceDataTools.QueryTaxRules(Snapshot(), " us ", 500, 0);
        ListResult<TaxRuleDto> unknown = ReferenceDataTools.QueryTaxRules(Snapshot(), "XX", 500, 0);

        Assert.Equal(new[] { "DE", "US" }, all.Items.Select(r => r.CountryCode));
        Assert.Equal("United States", Assert.Single(us.Items).CountryName);
        Assert.Equal(0, unknown.TotalCount);
    }

    /// <summary>Verifies the manual-only and ticker filters of the mappings.</summary>
    [Fact]
    public void ListTickerMappings_FiltersManualAndTicker()
    {
        ListResult<TickerMappingDto> manual = ReferenceDataTools.QueryTickerMappings(Snapshot(), null, true, 500, 0);
        ListResult<TickerMappingDto> sxr8 = ReferenceDataTools.QueryTickerMappings(Snapshot(), "SXR8", false, 500, 0);
        ListResult<TickerMappingDto> all = ReferenceDataTools.QueryTickerMappings(Snapshot(), null, false, 500, 0);

        Assert.Equal("AAPL.US", Assert.Single(manual.Items).Ticker);
        Assert.Equal("SXR8.DE", Assert.Single(sxr8.Items).Ticker);
        Assert.Equal(2, all.TotalCount);
    }

    /// <summary>Verifies a stored mapping wins and is reported with its stored spelling.</summary>
    [Fact]
    public void ResolveTicker_UsesStoredMapping()
    {
        ResolvedTickerDto resolved = ReferenceDataTools.ResolveTicker(Snapshot(), " aapl.us ", null);

        Assert.Equal(new ResolvedTickerDto("AAPL.US", "AAPL", "US", "USD", "STOCK", "mapping"), resolved);
    }

    /// <summary>Verifies an unmapped ticker is inferred from its suffix, and that the ETF category changes the country.</summary>
    [Fact]
    public void ResolveTicker_InfersUnmappedTicker()
    {
        PortfolioSnapshot snapshot = Snapshot();

        ResolvedTickerDto cez = ReferenceDataTools.ResolveTicker(snapshot, "CEZ.CZ", null);
        ResolvedTickerDto etf = ReferenceDataTools.ResolveTicker(snapshot, "IUSA.DE", "etf");

        Assert.Equal(new ResolvedTickerDto("CEZ.CZ", "CEZ.PR", "CZ", "CZK", "STOCK", "inferred"), cez);
        Assert.Equal(new ResolvedTickerDto("IUSA.DE", "IUSA.DE", "IE", "EUR", "ETF", "inferred"), etf);
        Assert.Equal(2, snapshot.TickerMappings.Count);
    }

    /// <summary>Verifies an empty ticker is a tool error rather than the helper's fallback symbol.</summary>
    [Fact]
    public void ResolveTicker_RequiresTicker()
    {
        McpException ex = Assert.Throws<McpException>(() => ReferenceDataTools.ResolveTicker(Snapshot(), "  ", null));

        Assert.Contains("ticker is required", ex.Message);
    }

    // ---- list_dividends ---------------------------------------------------------------------------------------------

    /// <summary>Verifies dividends are newest first with yearly totals.</summary>
    [Fact]
    public void ListDividends_ReturnsNewestFirstWithYearTotals()
    {
        DividendListResult result = DividendTools.Query(Snapshot(), null, null, null, null, true, 500, 0);

        Assert.Equal(new[] { new DateOnly(2025, 6, 1), new DateOnly(2024, 6, 1) }, result.Items.Select(d => d.PayDate));
        Assert.Equal(
            new[]
            {
                new DividendYearTotalDto(2024, 8m, 1.2m, 6.8m, 1),
                new DividendYearTotalDto(2025, 12m, 1.8m, 10.2m, 1)
            },
            result.YearTotals);
    }

    /// <summary>Verifies year totals cover every matching record, not just the returned page.</summary>
    [Fact]
    public void ListDividends_YearTotalsIgnorePaging()
    {
        DividendListResult result = DividendTools.Query(Snapshot(), null, null, null, null, true, limit: 1, offset: 0);

        Assert.Equal(1, result.ReturnedCount);
        Assert.Equal(2, result.TotalCount);
        Assert.Equal(2, result.YearTotals.Count);
    }

    /// <summary>Verifies the year, date, ticker, and tax-adjustment filters, and that totals follow the filters.</summary>
    [Fact]
    public void ListDividends_AppliesFilters()
    {
        PortfolioSnapshot snapshot = Snapshot(doc => doc.Dividends.Add(new DividendRecord
        {
            Ticker = "AAPL.US",
            PayDate = new DateTime(2025, 9, 1),
            IsTaxAdjustment = true,
            WithholdingTaxBase = -0.6m,
            NetAmountBase = 0.6m
        }));

        DividendListResult in2025 = DividendTools.Query(snapshot, null, 2025, null, null, true, 500, 0);
        DividendListResult withoutAdjustments = DividendTools.Query(snapshot, null, 2025, null, null, false, 500, 0);
        DividendListResult byRange = DividendTools.Query(snapshot, null, null, "2024-01-01", "2024-12-31", true, 500, 0);
        DividendListResult otherTicker = DividendTools.Query(snapshot, "MSFT", null, null, null, true, 500, 0);

        Assert.Equal(2, in2025.TotalCount);
        Assert.Equal(new DividendYearTotalDto(2025, 12m, 1.2m, 10.8m, 2), Assert.Single(in2025.YearTotals));
        Assert.Equal(new DateOnly(2025, 6, 1), Assert.Single(withoutAdjustments.Items).PayDate);
        Assert.Equal(new DateOnly(2024, 6, 1), Assert.Single(byRange.Items).PayDate);
        Assert.Empty(otherTicker.Items);
        Assert.Empty(otherTicker.YearTotals);
    }
}
