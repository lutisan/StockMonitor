namespace StockMonitor.Mcp.Dtos;

/// <summary>Portfolio-wide totals in the base currency (same values as the app's summary tab).</summary>
/// <param name="OpenLotsCount">Number of open lots.</param>
/// <param name="ClosedLotsCount">Number of closed lots.</param>
/// <param name="DistinctInstrumentsCount">Number of distinct tickers.</param>
/// <param name="OpenInvestedBase">Purchase cost of open lots.</param>
/// <param name="OpenMarketValueBase">Current market value of open lots.</param>
/// <param name="OpenCapitalProfitBase">Unrealized capital profit of open lots (excluding dividends).</param>
/// <param name="ClosedRealizedProfitBase">Realized capital profit of closed lots (excluding dividends).</param>
/// <param name="TotalCapitalProfitBase">Open plus closed capital profit.</param>
/// <param name="TotalGrossDividendsBase">All dividends before withholding tax.</param>
/// <param name="TotalWithholdingTaxBase">All dividend withholding tax.</param>
/// <param name="TotalNetDividendsBase">All dividends after withholding tax.</param>
/// <param name="TotalFreeFundsInterestBase">Interest on free funds, net of its tax.</param>
/// <param name="TotalDepositsBase">All deposits.</param>
/// <param name="TotalOverallProfitBase">Capital profit plus net dividends, interest, and spin-off proceeds.</param>
/// <param name="TotalOverallReturnPercent">Overall profit relative to <paramref name="OpenInvestedBase"/>, in percent.</param>
public sealed record PortfolioSummaryDto(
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
    decimal TotalOverallReturnPercent);

/// <summary>Share of the open positions' market value held in one group (ticker, country, or currency).</summary>
/// <param name="Label">Group key, for example <c>AAPL.US</c>, <c>US</c>, or <c>USD</c>.</param>
/// <param name="ValueBase">Market value of the group's open lots in the base currency.</param>
/// <param name="SharePercent">Share of the total open market value, in percent.</param>
public sealed record AllocationSliceDto(string Label, decimal ValueBase, decimal SharePercent);

/// <summary>One open or closed position lot. <c>*Native</c> amounts are in <paramref name="StockCurrency"/>, <c>*Base</c> amounts in the base currency.</summary>
/// <param name="Id">Stable lot identifier.</param>
/// <param name="ExternalPositionId">Broker position ID.</param>
/// <param name="Ticker">Broker ticker, for example <c>AAPL.US</c>.</param>
/// <param name="CompanyName">Instrument name.</param>
/// <param name="YahooSymbol">Yahoo Finance symbol used for prices.</param>
/// <param name="Category">Instrument category, for example <c>STOCK</c> or <c>ETF</c>.</param>
/// <param name="CountryCode">ISO country code used for withholding tax.</param>
/// <param name="StockCurrency">Trading currency of the instrument.</param>
/// <param name="Status"><c>Open</c> or <c>Closed</c>.</param>
/// <param name="TradeType">Trade direction, for example <c>BUY</c>.</param>
/// <param name="Quantity">Number of shares.</param>
/// <param name="OpenDate">Open timestamp.</param>
/// <param name="CloseDate">Close timestamp, or <see langword="null"/> while open.</param>
/// <param name="OpenPriceNative">Purchase price per share.</param>
/// <param name="CloseOrCurrentPriceNative">Close price if closed, otherwise current market price, per share.</param>
/// <param name="CurrentMarketPriceNative">Latest market price per share.</param>
/// <param name="OpenCostNative">Purchase cost including open commission.</param>
/// <param name="CloseOrCurrentValueNative">Close value if closed, otherwise current market value.</param>
/// <param name="CapitalProfitLossNative">Capital profit or loss, excluding dividends.</param>
/// <param name="OpenPriceBase">Purchase price per share in the base currency.</param>
/// <param name="CloseOrCurrentPriceBase">Close or current price per share in the base currency.</param>
/// <param name="OpenCostBase">Purchase cost in the base currency.</param>
/// <param name="CloseOrCurrentValueBase">Close or current value in the base currency.</param>
/// <param name="CapitalProfitLossBase">Capital profit or loss in the base currency, excluding dividends.</param>
/// <param name="CapitalReturnPercent">Capital return in percent.</param>
/// <param name="GrossDividendsBase">Dividends allocated to this lot before withholding tax.</param>
/// <param name="WithholdingTaxBase">Withholding tax on this lot's dividends.</param>
/// <param name="NetDividendsBase">Dividends allocated to this lot after withholding tax.</param>
/// <param name="SpinoffProceedsBase">Spin-off cash proceeds allocated to this lot.</param>
/// <param name="TotalProfitBase">Capital profit plus net dividends and spin-off proceeds.</param>
/// <param name="TotalReturnPercent">Total return in percent.</param>
/// <param name="EffectiveDividendTaxRatePercent">Withholding tax rate applied to this lot's dividends.</param>
/// <param name="OpenCommission">Commission paid when opening, as reported by the broker.</param>
/// <param name="CloseCommission">Commission paid when closing, as reported by the broker.</param>
/// <param name="SecFee">SEC fee, as reported by the broker.</param>
/// <param name="FinancialTransactionTax">Financial transaction tax, as reported by the broker.</param>
/// <param name="Swap">Overnight swap adjustments.</param>
/// <param name="Rollover">Rollover adjustments.</param>
/// <param name="StopLoss">Stop-loss level, if set.</param>
/// <param name="TakeProfit">Take-profit level, if set.</param>
/// <param name="IsOpenPriceManual">Whether the open price was overridden manually.</param>
/// <param name="IsClosePriceManual">Whether the close price was overridden manually.</param>
/// <param name="Comment">User comment.</param>
/// <param name="Source">Where the lot came from, for example <c>XtbImport</c>.</param>
public sealed record LotDto(
    Guid Id,
    string ExternalPositionId,
    string Ticker,
    string CompanyName,
    string YahooSymbol,
    string Category,
    string CountryCode,
    string StockCurrency,
    string Status,
    string TradeType,
    decimal Quantity,
    DateTime OpenDate,
    DateTime? CloseDate,
    decimal OpenPriceNative,
    decimal CloseOrCurrentPriceNative,
    decimal CurrentMarketPriceNative,
    decimal OpenCostNative,
    decimal CloseOrCurrentValueNative,
    decimal CapitalProfitLossNative,
    decimal OpenPriceBase,
    decimal CloseOrCurrentPriceBase,
    decimal OpenCostBase,
    decimal CloseOrCurrentValueBase,
    decimal CapitalProfitLossBase,
    decimal CapitalReturnPercent,
    decimal GrossDividendsBase,
    decimal WithholdingTaxBase,
    decimal NetDividendsBase,
    decimal SpinoffProceedsBase,
    decimal TotalProfitBase,
    decimal TotalReturnPercent,
    decimal EffectiveDividendTaxRatePercent,
    decimal OpenCommission,
    decimal CloseCommission,
    decimal SecFee,
    decimal FinancialTransactionTax,
    decimal Swap,
    decimal Rollover,
    decimal? StopLoss,
    decimal? TakeProfit,
    bool IsOpenPriceManual,
    bool IsClosePriceManual,
    string Comment,
    string Source);

/// <summary>One point of the daily portfolio curve; all amounts in the base currency.</summary>
/// <param name="Date">Day of the point.</param>
/// <param name="CumulativeDepositsBase">Deposits up to this day.</param>
/// <param name="CumulativeInvestedBase">Cost of positions held on this day.</param>
/// <param name="HoldingsMarketValueBase">Market value of positions held on this day.</param>
/// <param name="RealizedCapitalProfitBase">Realized capital profit up to this day.</param>
/// <param name="CumulativeNetDividendsBase">Net dividends received up to this day.</param>
/// <param name="CumulativeNetInterestBase">Net free-funds interest up to this day.</param>
/// <param name="TotalPortfolioValueBase">Total portfolio value on this day.</param>
/// <param name="TotalProfitBase">Total profit on this day.</param>
/// <param name="TotalReturnPercent">Total profit relative to invested capital, in percent.</param>
public sealed record HistoryPointDto(
    DateOnly Date,
    decimal CumulativeDepositsBase,
    decimal CumulativeInvestedBase,
    decimal HoldingsMarketValueBase,
    decimal RealizedCapitalProfitBase,
    decimal CumulativeNetDividendsBase,
    decimal CumulativeNetInterestBase,
    decimal TotalPortfolioValueBase,
    decimal TotalProfitBase,
    decimal TotalReturnPercent);
