using StockMonitor.Mcp;
using StockMonitor.Models;

namespace StockMonitor.Tests;

/// <summary>Builds small, already "calculated" portfolios for MCP snapshot tests without network or FX access.</summary>
internal static class McpTestData
{
    /// <summary>Creates a document with two open lots, one closed lot, cash operations, dividends, tax rules, and mappings.</summary>
    internal static PortfolioDocument CreateDocument()
    {
        return new PortfolioDocument
        {
            AccountNumber = "12345",
            ReportGeneratedUtc = new DateTime(2025, 11, 1, 10, 0, 0, DateTimeKind.Utc),
            Settings = new AppSettings { BaseCurrency = "EUR", LastMarketSyncUtc = new DateTime(2025, 11, 2, 8, 0, 0, DateTimeKind.Utc) },
            Lots =
            [
                new PositionLot
                {
                    Ticker = "SXR8.DE", CompanyName = "iShares Core S&P 500", CountryCode = "DE", StockCurrency = "EUR",
                    Category = "ETF", Quantity = 1m, OpenDate = new DateTime(2024, 5, 1),
                    OpenCostBase = 400m, CloseOrCurrentValueBase = 500m, CapitalProfitLossBase = 100m, TotalProfitBase = 100m
                },
                new PositionLot
                {
                    Ticker = "AAPL.US", CompanyName = "Apple", YahooSymbol = "AAPL", CountryCode = "US", StockCurrency = "USD",
                    Quantity = 10m, OpenDate = new DateTime(2024, 1, 10),
                    OpenPrice = 100m, CloseOrCurrentPrice = 150m, CurrentMarketPrice = 150m,
                    OpenCost = 1100m, CloseOrCurrentValue = 1500m, CapitalProfitLoss = 400m,
                    OpenPriceBase = 90m, CloseOrCurrentPriceBase = 140m,
                    OpenCostBase = 1000m, CloseOrCurrentValueBase = 1500m, CapitalProfitLossBase = 500m, CapitalReturnPercent = 50m,
                    GrossDividends = 20m, WithholdingTax = 3m, NetDividendsBase = 17m, TotalProfitBase = 517m,
                    EffectiveDividendTaxRate = 15m, Comment = "core holding"
                },
                new PositionLot
                {
                    Ticker = "CEZ.CZ", CompanyName = "CEZ", CountryCode = "CZ", StockCurrency = "CZK",
                    Quantity = 5m, OpenDate = new DateTime(2023, 3, 1), CloseDate = new DateTime(2024, 3, 1),
                    OpenCostBase = 250m, CloseOrCurrentValueBase = 200m, CapitalProfitLossBase = -50m, TotalProfitBase = -50m
                }
            ],
            CashFlows =
            [
                new AccountCashFlowRecord { OperationId = "1", OperationType = CashOperationType.Deposit, TimeUtc = new DateTime(2024, 1, 1), AmountEur = 2000m, AmountBase = 2000m },
                new AccountCashFlowRecord { OperationId = "3", OperationType = CashOperationType.Withdrawal, TimeUtc = new DateTime(2025, 3, 1), AmountEur = -100m, AmountBase = -100m },
                new AccountCashFlowRecord { OperationId = "2", OperationType = CashOperationType.FreeFundsInterest, TimeUtc = new DateTime(2025, 2, 1), AmountEur = 5m, AmountBase = 5m }
            ],
            Dividends =
            [
                new DividendRecord { Ticker = "AAPL.US", PayDate = new DateTime(2024, 6, 1), GrossAmountBase = 8m, WithholdingTaxBase = 1.2m, NetAmountBase = 6.8m },
                new DividendRecord { Ticker = "AAPL.US", PayDate = new DateTime(2025, 6, 1, 14, 30, 0), GrossAmountBase = 12m, WithholdingTaxBase = 1.8m, NetAmountBase = 10.2m, IsFromBrokerReport = false }
            ],
            TaxRules =
            [
                new CountryTaxRule { CountryCode = "US", CountryName = "United States", StandardRatePercent = 30m, AppliedRatePercent = 15m },
                new CountryTaxRule { CountryCode = "DE", CountryName = "Germany", StandardRatePercent = 26.375m, AppliedRatePercent = 26.375m }
            ],
            TickerMappings =
            [
                new TickerMapping { Ticker = "SXR8.DE", YahooSymbol = "SXR8.DE", CountryCode = "DE", Currency = "EUR", Category = "ETF" },
                new TickerMapping { Ticker = "AAPL.US", YahooSymbol = "AAPL", CountryCode = "US", Currency = "USD", IsManualOverride = true }
            ]
        };
    }

    /// <summary>Creates a read context over <paramref name="doc"/> as <c>MainViewModel</c> would.</summary>
    internal static PortfolioReadContext CreateContext(PortfolioDocument doc, string? filePath = @"C:\data\portfolio.json") =>
        new(
            doc,
            [
                new PortfolioHistoryPoint { Date = new DateTime(2025, 1, 2), TotalPortfolioValueBase = 2100m },
                new PortfolioHistoryPoint { Date = new DateTime(2025, 1, 1), TotalPortfolioValueBase = 2000m }
            ],
            filePath,
            IsEncrypted: true,
            HasUnsavedChanges: false,
            BaseCurrency: "EUR",
            StatusMessage: "Ready");
}

/// <summary>
/// Test double for <see cref="IPortfolioReadSource"/> serving <see cref="McpTestData.CreateDocument"/>,
/// optionally busy (never idle) or failing.
/// </summary>
internal sealed class FakePortfolioReadSource : IPortfolioReadSource
{
    /// <summary>Gets or sets a value indicating whether reads wait forever, as if an operation never finished.</summary>
    public bool IsBusy { get; set; }

    /// <summary>Gets or sets an exception every read throws.</summary>
    public Exception? Error { get; set; }

    /// <inheritdoc />
    public async Task<T> ReadWhenIdleAsync<T>(Func<PortfolioReadContext, T> read, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        if (Error is not null)
        {
            throw Error;
        }

        if (IsBusy)
        {
            await Task.Delay(Timeout.InfiniteTimeSpan, cancellationToken);
        }

        return read(McpTestData.CreateContext(McpTestData.CreateDocument()));
    }
}
