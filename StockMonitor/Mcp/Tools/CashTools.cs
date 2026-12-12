using System.ComponentModel;
using ModelContextProtocol.Server;
using StockMonitor.Mcp.Dtos;
using StockMonitor.Models;

namespace StockMonitor.Mcp.Tools;

/// <summary>MCP tool listing the cash operations imported from the broker report.</summary>
/// <param name="snapshots">Source of consistent portfolio snapshots.</param>
[McpServerToolType]
internal sealed class CashTools(PortfolioSnapshotService snapshots)
{
    /// <summary>Description of the <c>type</c> argument; a test checks it names every <see cref="CashOperationType"/>.</summary>
    internal const string TypeDescription =
        "Only operations of this type: Deposit, Withdrawal, FreeFundsInterest, FreeFundsInterestTax, Dividend, " +
        "WithholdingTax, StockPurchase, StockSale, Commission, SecFee, FinancialTransactionTax, Spinoff, or Other.";

    /// <summary>Accepted values of the <c>type</c> argument, generated from <see cref="CashOperationType"/>.</summary>
    internal static readonly string[] TypeValues = Enum.GetNames<CashOperationType>();

    /// <summary>Lists cash operations.</summary>
    /// <param name="type">Optional operation type filter.</param>
    /// <param name="ticker">Optional ticker filter.</param>
    /// <param name="from">First day to include.</param>
    /// <param name="to">Last day to include.</param>
    /// <param name="limit">Maximum number of operations.</param>
    /// <param name="offset">Number of matching operations to skip.</param>
    /// <param name="cancellationToken">Cancelled when the client abandons the request.</param>
    /// <returns>One page of cash operations, newest first.</returns>
    [McpServerTool(
        Name = "list_cash_operations",
        Title = "Cash operations",
        ReadOnly = true,
        Destructive = false,
        Idempotent = true,
        OpenWorld = false,
        UseStructuredContent = true)]
    [Description(
        "Lists the cash operations imported from the broker report, newest first: deposits, withdrawals, interest on " +
        "free funds and its tax, dividends and withholding tax as booked by the broker, share purchases and sales, " +
        "commissions, fees, and taxes. amountEur is in the broker account currency (EUR), amountBase in the base " +
        "currency; negative amounts are debits. Paged: if totalCount is larger than offset + returnedCount, call " +
        "again with a higher offset.")]
    public async Task<ListResult<CashOperationDto>> ListCashOperationsAsync(
        [Description(TypeDescription)] string? type = null,
        [Description(
            "Only operations for this instrument. Matches the broker ticker (AAPL.US) or the ticker without its " +
            "exchange suffix (AAPL), ignoring case.")]
        string? ticker = null,
        [Description("First day to include, yyyy-MM-dd.")] string? from = null,
        [Description("Last day to include, yyyy-MM-dd.")] string? to = null,
        [Description("Maximum number of operations to return, 1 to 5000.")] int limit = ToolArguments.DefaultLimit,
        [Description("Number of matching operations to skip, for paging.")] int offset = 0,
        CancellationToken cancellationToken = default)
    {
        PortfolioSnapshot snapshot = await snapshots.GetSnapshotAsync(cancellationToken).ConfigureAwait(false);
        return Query(snapshot, type, ticker, from, to, limit, offset);
    }

    /// <summary>Applies the <c>list_cash_operations</c> arguments to a snapshot.</summary>
    /// <param name="snapshot">Portfolio data.</param>
    /// <param name="type">Optional <see cref="CashOperationType"/> name, any case.</param>
    /// <param name="ticker">Optional ticker filter, see <see cref="ToolArguments.MatchesTicker"/>.</param>
    /// <param name="from">First day to include, <c>yyyy-MM-dd</c>.</param>
    /// <param name="to">Last day to include, <c>yyyy-MM-dd</c>.</param>
    /// <param name="limit">Maximum number of operations.</param>
    /// <param name="offset">Number of matching operations to skip.</param>
    /// <returns>The result.</returns>
    /// <exception cref="ModelContextProtocol.McpException">An argument is invalid.</exception>
    internal static ListResult<CashOperationDto> Query(
        PortfolioSnapshot snapshot,
        string? type,
        string? ticker,
        string? from,
        string? to,
        int limit,
        int offset)
    {
        string? typeValue = ToolArguments.ParseChoice(type, "type", TypeValues);
        DateRange range = ToolArguments.ParseDateRange(from, to);
        Paging paging = Paging.Create(limit, offset);

        List<CashOperationDto> matching = snapshot.CashOperations
            .Where(c => typeValue is null || c.Type == typeValue)
            .Where(c => ToolArguments.MatchesTicker(ticker, c.Ticker))
            .Where(c => range.Contains(c.TimeUtc))
            .ToList();

        return ToolArguments.ToListResult(snapshot, matching, paging);
    }
}
