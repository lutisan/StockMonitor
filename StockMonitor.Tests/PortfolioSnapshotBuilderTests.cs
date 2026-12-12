using StockMonitor.Mcp;
using StockMonitor.Mcp.Dtos;
using StockMonitor.Models;
using StockMonitor.Services;

namespace StockMonitor.Tests;

/// <summary>
/// Unit tests for <see cref="PortfolioSnapshotBuilder"/> and <see cref="PortfolioSummaryCalculator"/> verifying that the
/// MCP snapshot copies every collection, labels native and base amounts correctly, and reports complete allocations.
/// </summary>
public sealed class PortfolioSnapshotBuilderTests
{
    private static readonly DateTime CapturedAt = new(2025, 11, 3, 12, 0, 0, DateTimeKind.Utc);

    private static PortfolioSnapshot Build(PortfolioDocument doc, string? filePath = @"C:\data\portfolio.json") =>
        PortfolioSnapshotBuilder.Build(McpTestData.CreateContext(doc, filePath), CapturedAt, "1.2.3");

    /// <summary>Verifies the summary totals, and that they match what the UI computes.</summary>
    [Fact]
    public void Build_SummaryMatchesUiCalculation()
    {
        PortfolioDocument doc = McpTestData.CreateDocument();

        PortfolioSnapshot snapshot = Build(doc);
        PortfolioSummary ui = PortfolioSummaryCalculator.Compute(doc);

        Assert.Equal(2, snapshot.Summary.OpenLotsCount);
        Assert.Equal(1, snapshot.Summary.ClosedLotsCount);
        Assert.Equal(3, snapshot.Summary.DistinctInstrumentsCount);
        Assert.Equal(1400m, snapshot.Summary.OpenInvestedBase);
        Assert.Equal(2000m, snapshot.Summary.OpenMarketValueBase);
        Assert.Equal(600m, snapshot.Summary.OpenCapitalProfitBase);
        Assert.Equal(-50m, snapshot.Summary.ClosedRealizedProfitBase);
        Assert.Equal(550m, snapshot.Summary.TotalCapitalProfitBase);
        Assert.Equal(17m, snapshot.Summary.TotalNetDividendsBase);
        Assert.Equal(5m, snapshot.Summary.TotalFreeFundsInterestBase);
        Assert.Equal(2000m, snapshot.Summary.TotalDepositsBase);
        Assert.Equal(572m, snapshot.Summary.TotalOverallProfitBase);

        Assert.Equal(ui.TotalOverallProfitBase, snapshot.Summary.TotalOverallProfitBase);
        Assert.Equal(ui.TotalOverallReturnPercent, snapshot.Summary.TotalOverallReturnPercent);
        Assert.Equal(ui.OpenMarketValueBase, snapshot.Summary.OpenMarketValueBase);
    }

    /// <summary>Verifies app state fields, including that an unsaved document reports no file.</summary>
    [Fact]
    public void Build_MapsAppState()
    {
        PortfolioSnapshot saved = Build(McpTestData.CreateDocument());
        PortfolioSnapshot unsaved = Build(McpTestData.CreateDocument(), filePath: "");

        Assert.Equal(@"C:\data\portfolio.json", saved.AppState.File);
        Assert.Null(unsaved.AppState.File);
        Assert.True(saved.AppState.IsEncrypted);
        Assert.Equal("EUR", saved.AppState.BaseCurrency);
        Assert.Equal("12345", saved.AppState.AccountNumber);
        Assert.Equal(new DateTime(2025, 11, 2, 8, 0, 0, DateTimeKind.Utc), saved.AppState.LastMarketSyncUtc);
        Assert.Equal(2, saved.AppState.OpenLots);
        Assert.Equal(1, saved.AppState.ClosedLots);
        Assert.Equal(3, saved.AppState.CashOperations);
        Assert.Equal(2, saved.AppState.Dividends);
        Assert.Equal("1.2.3", saved.AppState.AppVersion);
        Assert.Equal(CapturedAt, saved.CapturedAtUtc);
        Assert.False(saved.IsStale);
    }

    /// <summary>Verifies that lots keep native and base amounts apart and are ordered like the positions grid.</summary>
    [Fact]
    public void Build_MapsLotsWithNativeAndBaseAmounts()
    {
        PortfolioSnapshot snapshot = Build(McpTestData.CreateDocument());

        Assert.Equal(["Apple", "CEZ", "iShares Core S&P 500"], snapshot.Lots.Select(l => l.CompanyName));

        LotDto apple = snapshot.Lots[0];
        Assert.Equal("AAPL.US", apple.Ticker);
        Assert.Equal("USD", apple.StockCurrency);
        Assert.Equal("Open", apple.Status);
        Assert.Equal(100m, apple.OpenPriceNative);
        Assert.Equal(1100m, apple.OpenCostNative);
        Assert.Equal(400m, apple.CapitalProfitLossNative);
        Assert.Equal(90m, apple.OpenPriceBase);
        Assert.Equal(1000m, apple.OpenCostBase);
        Assert.Equal(500m, apple.CapitalProfitLossBase);
        Assert.Equal(20m, apple.GrossDividendsBase);
        Assert.Equal(3m, apple.WithholdingTaxBase);
        Assert.Equal(17m, apple.NetDividendsBase);
        Assert.Equal(517m, apple.TotalProfitBase);
        Assert.Equal("core holding", apple.Comment);
        Assert.Equal("XtbImport", apple.Source);

        Assert.Equal("Closed", snapshot.Lots[1].Status);
        Assert.Equal(new DateTime(2024, 3, 1), snapshot.Lots[1].CloseDate);
    }

    /// <summary>Verifies allocations cover only open lots and sum to 100 %.</summary>
    [Fact]
    public void Build_AllocationsUseOpenLotsOnly()
    {
        PortfolioSnapshot snapshot = Build(McpTestData.CreateDocument());

        Assert.Equal(
            [new AllocationSliceDto("AAPL.US", 1500m, 75m), new AllocationSliceDto("SXR8.DE", 500m, 25m)],
            snapshot.AllocationByTicker);
        Assert.Equal(["US", "DE"], snapshot.AllocationByCountry.Select(s => s.Label));
        Assert.Equal(["USD", "EUR"], snapshot.AllocationByCurrency.Select(s => s.Label));
        Assert.Equal(100m, snapshot.AllocationByCountry.Sum(s => s.SharePercent));
    }

    /// <summary>Verifies that every ticker is returned, unlike the UI chart which shows only the top 14.</summary>
    [Fact]
    public void Build_AllocationByTicker_IsNotTruncated()
    {
        PortfolioDocument doc = new()
        {
            Lots = Enumerable.Range(1, 20)
                .Select(i => new PositionLot { Ticker = $"T{i:00}.US", CompanyName = $"Company {i:00}", CloseOrCurrentValueBase = i })
                .ToList()
        };

        PortfolioSnapshot snapshot = Build(doc);

        Assert.Equal(20, snapshot.AllocationByTicker.Count);
        Assert.Equal("T20.US", snapshot.AllocationByTicker[0].Label);
        Assert.Equal(14, PortfolioSummaryCalculator.Compute(doc).ByInstrument.Count);
    }

    /// <summary>Verifies that an empty portfolio produces zero shares instead of dividing by zero.</summary>
    [Fact]
    public void Build_EmptyDocument_ProducesEmptyCollections()
    {
        PortfolioSnapshot snapshot = Build(new PortfolioDocument());

        Assert.Empty(snapshot.Lots);
        Assert.Empty(snapshot.AllocationByTicker);
        Assert.Empty(snapshot.CashOperations);
        Assert.Empty(snapshot.Dividends);
        Assert.Equal(0m, snapshot.Summary.OpenMarketValueBase);
    }

    /// <summary>Verifies ordering and mapping of cash operations, dividends, history, tax rules, and ticker mappings.</summary>
    [Fact]
    public void Build_MapsReferenceCollections()
    {
        PortfolioSnapshot snapshot = Build(McpTestData.CreateDocument());

        Assert.Equal(["3", "2", "1"], snapshot.CashOperations.Select(c => c.OperationId));
        Assert.Equal("Withdrawal", snapshot.CashOperations[0].Type);
        Assert.Equal(-100m, snapshot.CashOperations[0].AmountBase);

        Assert.Equal([new DateOnly(2025, 6, 1), new DateOnly(2024, 6, 1)], snapshot.Dividends.Select(d => d.PayDate));
        Assert.Equal("Yahoo API", snapshot.Dividends[0].Source);
        Assert.Equal("XTB Report", snapshot.Dividends[1].Source);
        Assert.Equal(10.2m, snapshot.Dividends[0].NetAmountBase);

        Assert.Equal([new DateOnly(2025, 1, 1), new DateOnly(2025, 1, 2)], snapshot.History.Select(h => h.Date));
        Assert.Equal(2000m, snapshot.History[0].TotalPortfolioValueBase);

        Assert.Equal(["DE", "US"], snapshot.TaxRules.Select(r => r.CountryCode));
        Assert.Equal(15m, snapshot.TaxRules[1].AppliedRatePercent);

        Assert.Equal(["AAPL.US", "SXR8.DE"], snapshot.TickerMappings.Select(m => m.Ticker));
        Assert.True(snapshot.TickerMappings[0].IsManualOverride);
    }

    /// <summary>Verifies that later changes to the document do not leak into an existing snapshot.</summary>
    [Fact]
    public void Build_SnapshotIsIndependentOfLaterDocumentChanges()
    {
        PortfolioDocument doc = McpTestData.CreateDocument();
        PortfolioSnapshot snapshot = Build(doc);

        doc.Lots.Single(l => l.Ticker == "AAPL.US").Quantity = 999m;
        doc.Lots.Clear();
        doc.TaxRules[0].AppliedRatePercent = 0m;

        Assert.Equal(3, snapshot.Lots.Count);
        Assert.Equal(10m, snapshot.Lots.Single(l => l.Ticker == "AAPL.US").Quantity);
        Assert.Equal(15m, snapshot.TaxRules.Single(r => r.CountryCode == "US").AppliedRatePercent);
    }
}
