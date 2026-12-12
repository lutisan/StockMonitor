using System.ComponentModel;
using ModelContextProtocol;
using ModelContextProtocol.Server;
using StockMonitor.Mcp.Dtos;
using StockMonitor.Models;
using StockMonitor.Services;

namespace StockMonitor.Mcp.Tools;

/// <summary>MCP tools returning the portfolio's reference data: withholding-tax rules and ticker mappings.</summary>
/// <param name="snapshots">Source of consistent portfolio snapshots.</param>
[McpServerToolType]
internal sealed class ReferenceDataTools(PortfolioSnapshotService snapshots)
{
    /// <summary>Lists withholding-tax rules.</summary>
    /// <param name="countryCode">Optional country filter.</param>
    /// <param name="limit">Maximum number of rules.</param>
    /// <param name="offset">Number of matching rules to skip.</param>
    /// <param name="cancellationToken">Cancelled when the client abandons the request.</param>
    /// <returns>One page of rules, ordered by country code.</returns>
    [McpServerTool(
        Name = "list_tax_rules",
        Title = "Dividend withholding-tax rules",
        ReadOnly = true,
        Destructive = false,
        Idempotent = true,
        OpenWorld = false,
        UseStructuredContent = true)]
    [Description(
        "Lists the dividend withholding-tax rules by country used to compute net dividends: the statutory rate, the " +
        "rate actually applied (for example a treaty rate), whether the rate is unknown, the portfolio's tickers from " +
        "that country, and user notes. Ordered by country code.")]
    public async Task<ListResult<TaxRuleDto>> ListTaxRulesAsync(
        [Description("Only the rule for this two-letter country code, for example US or DE.")] string? countryCode = null,
        [Description("Maximum number of rules to return, 1 to 5000.")] int limit = ToolArguments.DefaultLimit,
        [Description("Number of matching rules to skip, for paging.")] int offset = 0,
        CancellationToken cancellationToken = default)
    {
        PortfolioSnapshot snapshot = await snapshots.GetSnapshotAsync(cancellationToken).ConfigureAwait(false);
        return QueryTaxRules(snapshot, countryCode, limit, offset);
    }

    /// <summary>Lists ticker mappings.</summary>
    /// <param name="ticker">Optional ticker filter.</param>
    /// <param name="manualOnly">Whether to return only manually edited mappings.</param>
    /// <param name="limit">Maximum number of mappings.</param>
    /// <param name="offset">Number of matching mappings to skip.</param>
    /// <param name="cancellationToken">Cancelled when the client abandons the request.</param>
    /// <returns>One page of mappings, ordered by ticker.</returns>
    [McpServerTool(
        Name = "list_ticker_mappings",
        Title = "Ticker mappings",
        ReadOnly = true,
        Destructive = false,
        Idempotent = true,
        OpenWorld = false,
        UseStructuredContent = true)]
    [Description(
        "Lists the stored ticker mappings: how each broker ticker maps to a Yahoo Finance symbol (used for prices), a " +
        "country (used for withholding tax), a trading currency, and a category (STOCK or ETF). isManualOverride marks " +
        "mappings the user edited by hand, which imports never overwrite. Ordered by ticker. Paged: if totalCount is " +
        "larger than offset + returnedCount, call again with a higher offset.")]
    public async Task<ListResult<TickerMappingDto>> ListTickerMappingsAsync(
        [Description(
            "Only mappings for this instrument. Matches the broker ticker (AAPL.US), the ticker without its exchange " +
            "suffix (AAPL), or the Yahoo symbol, ignoring case.")]
        string? ticker = null,
        [Description("Set to true to return only mappings the user edited by hand.")] bool manualOnly = false,
        [Description("Maximum number of mappings to return, 1 to 5000.")] int limit = ToolArguments.DefaultLimit,
        [Description("Number of matching mappings to skip, for paging.")] int offset = 0,
        CancellationToken cancellationToken = default)
    {
        PortfolioSnapshot snapshot = await snapshots.GetSnapshotAsync(cancellationToken).ConfigureAwait(false);
        return QueryTickerMappings(snapshot, ticker, manualOnly, limit, offset);
    }

    /// <summary>Resolves a broker ticker the way an import would, without storing anything.</summary>
    /// <param name="ticker">Broker ticker.</param>
    /// <param name="category">Optional instrument category.</param>
    /// <param name="cancellationToken">Cancelled when the client abandons the request.</param>
    /// <returns>The resolved metadata and where it came from.</returns>
    [McpServerTool(
        Name = "resolve_ticker",
        Title = "Resolve a broker ticker",
        ReadOnly = true,
        Destructive = false,
        Idempotent = true,
        OpenWorld = false,
        UseStructuredContent = true)]
    [Description(
        "Shows how StockMonitor maps a broker ticker, including one that is not in the portfolio: the Yahoo Finance " +
        "symbol, country, trading currency and category. source is 'mapping' when the portfolio has a stored mapping " +
        "for the ticker, or 'inferred' when it is derived from the exchange suffix (.US, .DE, .NL, .FR, .CH, .CZ, .UK, " +
        ".AT) or exchange prefix (EPA:, AMS:, ETR:, LON:, VIE:). Nothing is saved.")]
    public async Task<ResolvedTickerDto> ResolveTickerAsync(
        [Description("Broker ticker to resolve, for example AAPL.US or SXR8.DE.")] string ticker,
        [Description(
            "Instrument category, STOCK or ETF, if known. For an inferred mapping, ETF changes the country of " +
            "European listings to IE.")]
        string? category = null,
        CancellationToken cancellationToken = default)
    {
        PortfolioSnapshot snapshot = await snapshots.GetSnapshotAsync(cancellationToken).ConfigureAwait(false);
        return ResolveTicker(snapshot, ticker, category);
    }

    /// <summary>Applies the <c>list_tax_rules</c> arguments to a snapshot.</summary>
    /// <param name="snapshot">Portfolio data.</param>
    /// <param name="countryCode">Optional country code, any case.</param>
    /// <param name="limit">Maximum number of rules.</param>
    /// <param name="offset">Number of matching rules to skip.</param>
    /// <returns>The result.</returns>
    /// <exception cref="McpException">An argument is invalid.</exception>
    internal static ListResult<TaxRuleDto> QueryTaxRules(PortfolioSnapshot snapshot, string? countryCode, int limit, int offset)
    {
        Paging paging = Paging.Create(limit, offset);
        string? wanted = string.IsNullOrWhiteSpace(countryCode) ? null : countryCode.Trim();

        List<TaxRuleDto> matching = snapshot.TaxRules
            .Where(r => wanted is null || r.CountryCode.Trim().Equals(wanted, StringComparison.OrdinalIgnoreCase))
            .ToList();

        return ToolArguments.ToListResult(snapshot, matching, paging);
    }

    /// <summary>Applies the <c>list_ticker_mappings</c> arguments to a snapshot.</summary>
    /// <param name="snapshot">Portfolio data.</param>
    /// <param name="ticker">Optional ticker filter, see <see cref="ToolArguments.MatchesTicker"/>.</param>
    /// <param name="manualOnly">Whether to return only manually edited mappings.</param>
    /// <param name="limit">Maximum number of mappings.</param>
    /// <param name="offset">Number of matching mappings to skip.</param>
    /// <returns>The result.</returns>
    /// <exception cref="McpException">An argument is invalid.</exception>
    internal static ListResult<TickerMappingDto> QueryTickerMappings(
        PortfolioSnapshot snapshot,
        string? ticker,
        bool manualOnly,
        int limit,
        int offset)
    {
        Paging paging = Paging.Create(limit, offset);

        List<TickerMappingDto> matching = snapshot.TickerMappings
            .Where(m => !manualOnly || m.IsManualOverride)
            .Where(m => ToolArguments.MatchesTicker(ticker, m.Ticker, m.YahooSymbol))
            .ToList();

        return ToolArguments.ToListResult(snapshot, matching, paging);
    }

    /// <summary>
    /// Resolves <paramref name="ticker"/> with <see cref="TickerMappingHelper.Resolve"/> against a copy of the stored
    /// mapping, so nothing in the document changes (unlike <see cref="TickerMappingHelper.ResolveOrUpsert"/>).
    /// </summary>
    /// <param name="snapshot">Portfolio data.</param>
    /// <param name="ticker">Broker ticker.</param>
    /// <param name="category">Optional instrument category.</param>
    /// <returns>The result.</returns>
    /// <exception cref="McpException"><paramref name="ticker"/> is empty.</exception>
    internal static ResolvedTickerDto ResolveTicker(PortfolioSnapshot snapshot, string? ticker, string? category)
    {
        if (string.IsNullOrWhiteSpace(ticker))
        {
            throw new McpException("ticker is required, for example AAPL.US or SXR8.DE.");
        }

        string trimmed = ticker.Trim();
        string? categoryValue = string.IsNullOrWhiteSpace(category) ? null : category.Trim().ToUpperInvariant();

        TickerMappingDto? stored = snapshot.TickerMappings
            .FirstOrDefault(m => m.Ticker.Equals(trimmed, StringComparison.OrdinalIgnoreCase));
        TickerMapping[]? mappings = stored is null
            ? null
            :
            [
                new TickerMapping
                {
                    Ticker = stored.Ticker,
                    CompanyName = stored.CompanyName,
                    YahooSymbol = stored.YahooSymbol,
                    CountryCode = stored.CountryCode,
                    Currency = stored.Currency,
                    Category = stored.Category,
                    IsManualOverride = stored.IsManualOverride
                }
            ];

        TickerMappingHelper.InstrumentMeta meta = TickerMappingHelper.Resolve(trimmed, categoryValue, mappings);
        return new ResolvedTickerDto(
            stored?.Ticker ?? trimmed,
            meta.YahooSymbol,
            meta.CountryCode,
            meta.Currency,
            meta.Category,
            stored is null ? "inferred" : "mapping");
    }
}
