using StockMonitor.Mcp.Dtos;
using StockMonitor.Models;
using StockMonitor.Services;

namespace StockMonitor.Mcp;

/// <summary>
/// Copies a <see cref="PortfolioReadContext"/> into an immutable <see cref="PortfolioSnapshot"/>.
/// Pure and free of WPF dependencies, so it can be unit-tested from a plain <see cref="PortfolioDocument"/>.
/// </summary>
internal static class PortfolioSnapshotBuilder
{
    /// <summary>Builds a snapshot. Call only while the context is valid (inside the read callback).</summary>
    /// <param name="context">Consistent view of the open portfolio.</param>
    /// <param name="capturedAtUtc">Capture time to record on the snapshot.</param>
    /// <param name="appVersion">StockMonitor version reported in <see cref="AppStateDto.AppVersion"/>.</param>
    /// <returns>The snapshot; it holds no references to document objects.</returns>
    internal static PortfolioSnapshot Build(PortfolioReadContext context, DateTime capturedAtUtc, string appVersion)
    {
        ArgumentNullException.ThrowIfNull(context);
        PortfolioDocument doc = context.Document;

        PortfolioSummary summary = PortfolioSummaryCalculator.Compute(doc);
        List<PositionLot> openLots = doc.Lots.Where(l => !l.CloseDate.HasValue).ToList();

        return new PortfolioSnapshot(
            BuildAppState(context, summary, appVersion),
            BuildSummary(summary),
            BuildAllocation(openLots, l => l.Ticker),
            BuildAllocation(openLots, l => l.CountryCode),
            BuildAllocation(openLots, l => l.StockCurrency),
            doc.Lots
                .OrderBy(l => l.CompanyName, StringComparer.OrdinalIgnoreCase)
                .ThenBy(l => l.OpenDate)
                .Select(ToDto)
                .ToList(),
            doc.CashFlows
                .OrderByDescending(c => c.TimeUtc)
                .Select(ToDto)
                .ToList(),
            doc.TaxRules
                .OrderBy(r => r.CountryCode, StringComparer.OrdinalIgnoreCase)
                .Select(ToDto)
                .ToList(),
            doc.TickerMappings
                .OrderBy(m => m.Ticker, StringComparer.OrdinalIgnoreCase)
                .Select(ToDto)
                .ToList(),
            context.History
                .OrderBy(h => h.Date)
                .Select(ToDto)
                .ToList(),
            doc.Dividends
                .OrderByDescending(d => d.PayDate)
                .Select(ToDto)
                .ToList())
        {
            CapturedAtUtc = capturedAtUtc
        };
    }

    private static AppStateDto BuildAppState(PortfolioReadContext context, PortfolioSummary summary, string appVersion)
    {
        PortfolioDocument doc = context.Document;
        return new AppStateDto(
            string.IsNullOrWhiteSpace(context.FilePath) ? null : context.FilePath,
            context.IsEncrypted,
            context.HasUnsavedChanges,
            doc.AccountNumber,
            doc.ReportGeneratedUtc,
            context.BaseCurrency,
            doc.Settings.LastMarketSyncUtc,
            summary.OpenLotsCount,
            summary.ClosedLotsCount,
            summary.DistinctInstrumentsCount,
            doc.CashFlows.Count,
            doc.Dividends.Count,
            context.StatusMessage,
            appVersion);
    }

    private static PortfolioSummaryDto BuildSummary(PortfolioSummary s) => new(
        s.OpenLotsCount,
        s.ClosedLotsCount,
        s.DistinctInstrumentsCount,
        s.OpenInvestedBase,
        s.OpenMarketValueBase,
        s.OpenCapitalProfitBase,
        s.ClosedRealizedProfitBase,
        s.TotalCapitalProfitBase,
        s.TotalGrossDividendsBase,
        s.TotalWithholdingTaxBase,
        s.TotalNetDividendsBase,
        s.TotalFreeFundsInterestBase,
        s.TotalDepositsBase,
        s.TotalOverallProfitBase,
        s.TotalOverallReturnPercent);

    /// <summary>
    /// Groups open lots by <paramref name="keySelector"/>. Unlike the UI chart (top 14 instruments),
    /// every group is returned so the assistant sees the complete allocation.
    /// </summary>
    private static List<AllocationSliceDto> BuildAllocation(List<PositionLot> openLots, Func<PositionLot, string> keySelector)
    {
        decimal total = openLots.Sum(l => l.CloseOrCurrentValueBase);

        return openLots
            .GroupBy(l => NormalizeKey(keySelector(l)), StringComparer.OrdinalIgnoreCase)
            .Select(g =>
            {
                decimal value = g.Sum(l => l.CloseOrCurrentValueBase);
                decimal share = total > 0m ? Math.Round(value / total * 100m, 2) : 0m;
                return new AllocationSliceDto(g.Key, Math.Round(value, 2), share);
            })
            .OrderByDescending(s => s.ValueBase)
            .ThenBy(s => s.Label, StringComparer.OrdinalIgnoreCase)
            .ToList();
    }

    private static string NormalizeKey(string? key) =>
        string.IsNullOrWhiteSpace(key) ? "UNKNOWN" : key.Trim().ToUpperInvariant();

    private static LotDto ToDto(PositionLot l) => new(
        l.Id,
        l.ExternalPositionId,
        l.Ticker,
        l.CompanyName,
        l.YahooSymbol,
        l.Category,
        l.CountryCode,
        l.StockCurrency,
        l.Status.ToString(),
        l.TradeType,
        l.Quantity,
        l.OpenDate,
        l.CloseDate,
        l.OpenPrice,
        l.CloseOrCurrentPrice,
        l.CurrentMarketPrice,
        l.OpenCost,
        l.CloseOrCurrentValue,
        l.CapitalProfitLoss,
        l.OpenPriceBase,
        l.CloseOrCurrentPriceBase,
        l.OpenCostBase,
        l.CloseOrCurrentValueBase,
        l.CapitalProfitLossBase,
        l.CapitalReturnPercent,
        l.GrossDividends,
        l.WithholdingTax,
        l.NetDividendsBase,
        l.SpinoffProceedsBase,
        l.TotalProfitBase,
        l.TotalReturnPercent,
        l.EffectiveDividendTaxRate,
        l.OpenCommission,
        l.CloseCommission,
        l.SecFee,
        l.FinancialTransactionTax,
        l.Swap,
        l.Rollover,
        l.StopLoss,
        l.TakeProfit,
        l.IsOpenPriceManual,
        l.IsClosePriceManual,
        l.Comment,
        l.Source.ToString());

    private static CashOperationDto ToDto(AccountCashFlowRecord c) => new(
        c.OperationId,
        c.OperationType.ToString(),
        c.RawType,
        c.Instrument,
        c.Ticker,
        c.Category,
        c.TimeUtc,
        c.AmountEur,
        c.AmountBase,
        c.Comment,
        c.Product,
        c.PositionId);

    private static TaxRuleDto ToDto(CountryTaxRule r) => new(
        r.CountryCode,
        r.CountryName,
        r.StandardRatePercent,
        r.AppliedRatePercent,
        r.IsTaxUnknown,
        r.SampleTickers,
        r.Notes);

    private static TickerMappingDto ToDto(TickerMapping m) => new(
        m.Ticker,
        m.CompanyName,
        m.YahooSymbol,
        m.CountryCode,
        m.Currency,
        m.Category,
        m.IsManualOverride);

    private static HistoryPointDto ToDto(PortfolioHistoryPoint h) => new(
        DateOnly.FromDateTime(h.Date),
        h.CumulativeDepositsBase,
        h.CumulativeInvestedBase,
        h.HoldingsMarketValueBase,
        h.RealizedCapitalProfitBase,
        h.CumulativeNetDividendsBase,
        h.CumulativeNetInterestBase,
        h.TotalPortfolioValueBase,
        h.TotalProfitBase,
        h.TotalReturnPercent);

    private static DividendDto ToDto(DividendRecord d) => new(
        d.Id,
        d.Ticker,
        d.CompanyName,
        d.Category,
        DateOnly.FromDateTime(d.PayDate),
        d.DividendPerShareNative,
        d.NativeCurrency,
        d.GrossAmountEur,
        d.WithholdingTaxEur,
        d.NetAmountEur,
        d.GrossAmountBase,
        d.WithholdingTaxBase,
        d.NetAmountBase,
        d.TaxRatePercent,
        d.AnnualizedYieldPercent,
        d.IsSpinoff,
        d.IsTaxAdjustment,
        d.SourceLabel,
        d.IsPositionClosed,
        d.Comment);
}
