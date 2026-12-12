using StockMonitor.Models;

namespace StockMonitor.Services;

/// <summary>
/// Portfolio-wide totals and allocations in the document's base currency, shown on the summary tab
/// and returned to Claude by the MCP server.
/// </summary>
internal sealed record PortfolioSummary(
    int OpenLotsCount,
    int ClosedLotsCount,
    int DistinctInstrumentsCount,
    decimal OpenInvestedBase,
    decimal OpenMarketValueBase,
    decimal OpenCapitalProfitBase,
    decimal ClosedRealizedProfitBase,
    decimal TotalCapitalProfitBase,
    decimal TotalGrossDividendsBase,
    decimal TotalWithholdingTaxBase,
    decimal TotalNetDividendsBase,
    decimal TotalFreeFundsInterestBase,
    decimal TotalDepositsBase,
    decimal TotalOverallProfitBase,
    decimal TotalOverallReturnPercent,
    List<AllocationSlice> ByInstrument,
    List<AllocationSlice> ByCountry,
    List<PortfolioTreeMapItem> TreeMapItems,
    List<AllocationSlice> YearlyDividends);

/// <summary>
/// Computes <see cref="PortfolioSummary"/> from an already recalculated <see cref="PortfolioDocument"/>.
/// Shared by <c>MainViewModel</c> and the MCP snapshot builder so both report identical totals.
/// </summary>
internal static class PortfolioSummaryCalculator
{
    /// <summary>Computes totals and allocations from the lots, dividends, and cash flows of <paramref name="doc"/>.</summary>
    /// <param name="doc">Document whose calculated <c>*Base</c> values are current.</param>
    /// <returns>The computed summary.</returns>
    internal static PortfolioSummary Compute(PortfolioDocument doc)
    {
        List<PositionLot> openLots = doc.Lots.Where(l => !l.CloseDate.HasValue).ToList();
        List<PositionLot> closedLots = doc.Lots.Where(l => l.CloseDate.HasValue).ToList();

        int openCount = openLots.Count;
        int closedCount = closedLots.Count;
        int distinctTickers = doc.Lots
            .Select(l => l.Ticker)
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .Count();

        decimal openInvested = Math.Round(openLots.Sum(l => l.OpenCostBase), 2);
        decimal openMarket = Math.Round(openLots.Sum(l => l.CloseOrCurrentValueBase), 2);
        decimal openCapProfit = Math.Round(openLots.Sum(l => l.CapitalProfitLossBase), 2);
        decimal closedProfit = Math.Round(closedLots.Sum(l => l.CapitalProfitLossBase), 2);
        decimal totalCapProfit = Math.Round(openCapProfit + closedProfit, 2);

        decimal grossDiv = Math.Round(doc.Dividends.Sum(d => d.GrossAmountBase), 2);
        decimal whtDiv = Math.Round(doc.Dividends.Sum(d => d.WithholdingTaxBase), 2);
        decimal netDiv = Math.Round(doc.Dividends.Sum(d => d.NetAmountBase), 2);

        decimal freeFundsInt = Math.Round(
            doc.CashFlows
                .Where(c => c.OperationType == CashOperationType.FreeFundsInterest ||
                            c.OperationType == CashOperationType.FreeFundsInterestTax)
                .Sum(c => c.AmountBase), 2);

        decimal deposits = Math.Round(
            doc.CashFlows
                .Where(c => c.OperationType == CashOperationType.Deposit)
                .Sum(c => c.AmountBase), 2);

        decimal spinoffsBase = Math.Round(doc.Lots.Sum(l => l.SpinoffProceedsBase), 2);
        decimal overallProfit = Math.Round(totalCapProfit + netDiv + freeFundsInt + spinoffsBase, 2);
        decimal overallReturnPct = openInvested > 0
            ? Math.Round(overallProfit / openInvested * 100m, 2)
            : 0m;

        double totalOpenVal = (double)Math.Max(1m, openMarket);
        List<AllocationSlice> byInstrument = openLots
            .GroupBy(l => l.CompanyName)
            .Select(g => new { Name = g.Key, Val = (double)g.Sum(x => x.CloseOrCurrentValueBase) })
            .OrderByDescending(x => x.Val)
            .Take(14)
            .Select(grp => new AllocationSlice
            {
                Label = grp.Name,
                ValueBase = Math.Round(grp.Val, 2),
                SharePercent = Math.Round(grp.Val / totalOpenVal * 100.0, 2)
            })
            .ToList();

        List<AllocationSlice> byCountry = openLots
            .GroupBy(l => l.CountryCode)
            .Select(g => new { Country = g.Key, Val = (double)g.Sum(x => x.CloseOrCurrentValueBase) })
            .OrderByDescending(x => x.Val)
            .Select(grp => new AllocationSlice
            {
                Label = grp.Country,
                ValueBase = Math.Round(grp.Val, 2),
                SharePercent = Math.Round(grp.Val / totalOpenVal * 100.0, 2)
            })
            .ToList();

        List<PortfolioTreeMapItem> treeMapItems = openLots
            .GroupBy(l => new
            {
                Country = string.IsNullOrWhiteSpace(l.CountryCode) ? "OTHER" : l.CountryCode.Trim().ToUpperInvariant(),
                Company = string.IsNullOrWhiteSpace(l.CompanyName) ? l.Ticker : l.CompanyName.Trim(),
                Ticker = l.Ticker.Trim().ToUpperInvariant(),
                Category = string.IsNullOrWhiteSpace(l.Category) ? "STOCK" : l.Category.Trim().ToUpperInvariant()
            })
            .Select(g =>
            {
                decimal invested = g.Sum(x => x.OpenCostBase);
                decimal val = g.Sum(x => x.CloseOrCurrentValueBase);
                decimal profit = g.Sum(x => x.TotalProfitBase);
                double retPct = invested > 0m ? (double)Math.Round(profit / invested * 100m, 2) : 0.0;
                return new PortfolioTreeMapItem
                {
                    Country = g.Key.Country,
                    CompanyName = g.Key.Company,
                    Ticker = g.Key.Ticker,
                    Category = g.Key.Category,
                    ValueBase = Math.Round((double)val, 2),
                    SharePercent = Math.Round((double)val / totalOpenVal * 100.0, 2),
                    ProfitBase = Math.Round((double)profit, 2),
                    ReturnPercent = retPct
                };
            })
            .Where(x => x.ValueBase > 0.0)
            .OrderByDescending(x => x.ValueBase)
            .ToList();

        List<AllocationSlice> yearlyDivs = doc.Dividends
            .GroupBy(d => d.PayDate.Year)
            .OrderBy(g => g.Key)
            .Select(grp => new AllocationSlice
            {
                Label = grp.Key.ToString(),
                ValueBase = (double)Math.Round(grp.Sum(x => x.NetAmountBase), 2),
                SharePercent = (double)Math.Round(grp.Sum(x => x.WithholdingTaxBase), 2)
            })
            .ToList();

        return new PortfolioSummary(
            openCount,
            closedCount,
            distinctTickers,
            openInvested,
            openMarket,
            openCapProfit,
            closedProfit,
            totalCapProfit,
            grossDiv,
            whtDiv,
            netDiv,
            freeFundsInt,
            deposits,
            overallProfit,
            overallReturnPct,
            byInstrument,
            byCountry,
            treeMapItems,
            yearlyDivs);
    }
}
