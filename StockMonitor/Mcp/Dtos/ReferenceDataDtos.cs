namespace StockMonitor.Mcp.Dtos;

/// <summary>One imported cash operation from the broker report.</summary>
/// <param name="OperationId">Broker operation ID.</param>
/// <param name="Type">Normalized operation type, for example <c>Deposit</c> or <c>Withdrawal</c>.</param>
/// <param name="RawType">Operation type exactly as written in the broker report.</param>
/// <param name="Instrument">Instrument name, if the operation relates to one.</param>
/// <param name="Ticker">Ticker, if the operation relates to one.</param>
/// <param name="Category">Instrument category, if any.</param>
/// <param name="TimeUtc">Operation time (UTC).</param>
/// <param name="AmountEur">Amount in the broker account currency (EUR).</param>
/// <param name="AmountBase">Amount in the base currency.</param>
/// <param name="Comment">Broker comment.</param>
/// <param name="Product">Broker product name.</param>
/// <param name="PositionId">Related broker position ID, if any.</param>
public sealed record CashOperationDto(
    string OperationId,
    string Type,
    string RawType,
    string Instrument,
    string Ticker,
    string Category,
    DateTime TimeUtc,
    decimal AmountEur,
    decimal AmountBase,
    string Comment,
    string Product,
    string PositionId);

/// <summary>Dividend withholding-tax rule for one country.</summary>
/// <param name="CountryCode">ISO country code.</param>
/// <param name="CountryName">Country name.</param>
/// <param name="StandardRatePercent">Statutory withholding rate, in percent.</param>
/// <param name="AppliedRatePercent">Rate actually applied (for example the treaty rate), in percent.</param>
/// <param name="IsTaxUnknown">Whether the rate for this country is not known yet.</param>
/// <param name="SampleTickers">Tickers in the portfolio from this country.</param>
/// <param name="Notes">User notes.</param>
public sealed record TaxRuleDto(
    string CountryCode,
    string CountryName,
    decimal StandardRatePercent,
    decimal AppliedRatePercent,
    bool IsTaxUnknown,
    string SampleTickers,
    string Notes);

/// <summary>How a broker ticker maps to market data, currency, country, and category.</summary>
/// <param name="Ticker">Broker ticker, for example <c>SXR8.DE</c>.</param>
/// <param name="CompanyName">Instrument name.</param>
/// <param name="YahooSymbol">Yahoo Finance symbol used for prices.</param>
/// <param name="CountryCode">ISO country code used for withholding tax.</param>
/// <param name="Currency">Trading currency.</param>
/// <param name="Category">Instrument category.</param>
/// <param name="IsManualOverride">Whether the user edited this mapping by hand.</param>
public sealed record TickerMappingDto(
    string Ticker,
    string CompanyName,
    string YahooSymbol,
    string CountryCode,
    string Currency,
    string Category,
    bool IsManualOverride);

/// <summary>One dividend payment or withholding-tax adjustment.</summary>
/// <param name="Id">Stable record identifier.</param>
/// <param name="Ticker">Ticker that paid the dividend.</param>
/// <param name="CompanyName">Instrument name.</param>
/// <param name="Category">Instrument category.</param>
/// <param name="PayDate">Payment date.</param>
/// <param name="DividendPerShareNative">Gross dividend per share in <paramref name="NativeCurrency"/>, if known.</param>
/// <param name="NativeCurrency">Currency the dividend was declared in.</param>
/// <param name="GrossAmountEur">Gross amount in the broker account currency (EUR).</param>
/// <param name="WithholdingTaxEur">Withholding tax in EUR.</param>
/// <param name="NetAmountEur">Net amount in EUR.</param>
/// <param name="GrossAmountBase">Gross amount in the base currency.</param>
/// <param name="WithholdingTaxBase">Withholding tax in the base currency.</param>
/// <param name="NetAmountBase">Net amount in the base currency.</param>
/// <param name="TaxRatePercent">Withholding tax rate applied, in percent.</param>
/// <param name="AnnualizedYieldPercent">Estimated annualized yield relative to the linked lot cost, in percent.</param>
/// <param name="IsSpinoff">Whether this is a spin-off cash distribution.</param>
/// <param name="IsTaxAdjustment">Whether this is a standalone withholding-tax adjustment.</param>
/// <param name="Source"><c>XTB Report</c> or <c>Yahoo API</c>.</param>
/// <param name="IsPositionClosed">Whether the linked position is closed.</param>
/// <param name="Comment">User or broker comment.</param>
public sealed record DividendDto(
    Guid Id,
    string Ticker,
    string CompanyName,
    string Category,
    DateOnly PayDate,
    decimal? DividendPerShareNative,
    string NativeCurrency,
    decimal GrossAmountEur,
    decimal WithholdingTaxEur,
    decimal NetAmountEur,
    decimal GrossAmountBase,
    decimal WithholdingTaxBase,
    decimal NetAmountBase,
    decimal TaxRatePercent,
    decimal AnnualizedYieldPercent,
    bool IsSpinoff,
    bool IsTaxAdjustment,
    string Source,
    bool IsPositionClosed,
    string Comment);
