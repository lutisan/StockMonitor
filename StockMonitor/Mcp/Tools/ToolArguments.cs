using System.Globalization;
using ModelContextProtocol;
using StockMonitor.Mcp.Dtos;

namespace StockMonitor.Mcp.Tools;

/// <summary>
/// Argument parsing, filtering, and paging shared by the MCP tools. Invalid arguments throw <see cref="McpException"/>,
/// whose message the SDK returns to the client as a tool error, so messages say what is valid and never contain portfolio data.
/// </summary>
internal static class ToolArguments
{
    /// <summary>Number of items a list tool returns when the client does not pass <c>limit</c>.</summary>
    internal const int DefaultLimit = 500;

    /// <summary>Largest accepted <c>limit</c>; larger values are reduced to this.</summary>
    internal const int MaxLimit = 5000;

    /// <summary>Date format accepted by the <c>from</c> and <c>to</c> arguments.</summary>
    internal const string DateFormat = "yyyy-MM-dd";

    /// <summary>Matches <paramref name="value"/> against <paramref name="validValues"/>, ignoring case.</summary>
    /// <param name="value">Argument as sent by the client.</param>
    /// <param name="parameterName">Argument name, used in the error message.</param>
    /// <param name="validValues">Accepted values in their canonical spelling.</param>
    /// <returns>The canonical value, or <see langword="null"/> if <paramref name="value"/> is empty.</returns>
    /// <exception cref="McpException"><paramref name="value"/> is not one of <paramref name="validValues"/>.</exception>
    internal static string? ParseChoice(string? value, string parameterName, IReadOnlyList<string> validValues)
    {
        if (string.IsNullOrWhiteSpace(value))
        {
            return null;
        }

        string trimmed = value.Trim();
        string? match = validValues.FirstOrDefault(v => v.Equals(trimmed, StringComparison.OrdinalIgnoreCase));
        return match ?? throw new McpException(
            $"Unknown {parameterName} '{trimmed}'. Valid values: {string.Join(", ", validValues)}.");
    }

    /// <summary>Parses a <c>yyyy-MM-dd</c> date argument.</summary>
    /// <param name="value">Argument as sent by the client.</param>
    /// <param name="parameterName">Argument name, used in the error message.</param>
    /// <returns>The date, or <see langword="null"/> if <paramref name="value"/> is empty.</returns>
    /// <exception cref="McpException"><paramref name="value"/> is not a valid date in that format.</exception>
    internal static DateOnly? ParseDate(string? value, string parameterName)
    {
        if (string.IsNullOrWhiteSpace(value))
        {
            return null;
        }

        if (DateOnly.TryParseExact(value.Trim(), DateFormat, CultureInfo.InvariantCulture, DateTimeStyles.None, out DateOnly date))
        {
            return date;
        }

        throw new McpException($"{parameterName} must be a date in {DateFormat} format, for example 2025-01-31.");
    }

    /// <summary>Parses the <c>from</c> and <c>to</c> arguments and checks that they form a valid range.</summary>
    /// <param name="from">First day to include, as sent by the client.</param>
    /// <param name="to">Last day to include, as sent by the client.</param>
    /// <returns>The inclusive range; either end may be open.</returns>
    /// <exception cref="McpException">A date is invalid, or <paramref name="from"/> is after <paramref name="to"/>.</exception>
    internal static DateRange ParseDateRange(string? from, string? to)
    {
        DateOnly? fromDate = ParseDate(from, "from");
        DateOnly? toDate = ParseDate(to, "to");
        if (fromDate > toDate)
        {
            throw new McpException("from must be on or before to.");
        }

        return new DateRange(fromDate, toDate);
    }

    /// <summary>
    /// Checks whether a record's ticker matches a ticker filter. The filter matches, ignoring case, the broker ticker
    /// (<c>AAPL.US</c>), the broker ticker without its exchange suffix (<c>AAPL</c>), or the Yahoo symbol.
    /// </summary>
    /// <param name="filter">Filter sent by the client; empty matches everything.</param>
    /// <param name="ticker">Broker ticker of the record.</param>
    /// <param name="yahooSymbol">Yahoo symbol of the record, if it has one.</param>
    /// <returns><see langword="true"/> if the record matches.</returns>
    internal static bool MatchesTicker(string? filter, string? ticker, string? yahooSymbol = null)
    {
        if (string.IsNullOrWhiteSpace(filter))
        {
            return true;
        }

        string wanted = filter.Trim();
        if (string.Equals(ticker?.Trim(), wanted, StringComparison.OrdinalIgnoreCase) ||
            string.Equals(yahooSymbol?.Trim(), wanted, StringComparison.OrdinalIgnoreCase))
        {
            return true;
        }

        if (string.IsNullOrWhiteSpace(ticker))
        {
            return false;
        }

        string trimmedTicker = ticker.Trim();
        int suffixStart = trimmedTicker.LastIndexOf('.');
        return suffixStart > 0 &&
            trimmedTicker.AsSpan(0, suffixStart).Equals(wanted, StringComparison.OrdinalIgnoreCase);
    }

    /// <summary>Builds a <see cref="ListResult{T}"/> holding one page of <paramref name="matching"/>.</summary>
    /// <typeparam name="T">Item type.</typeparam>
    /// <param name="snapshot">Snapshot the items came from.</param>
    /// <param name="matching">All items that match the filters, in output order.</param>
    /// <param name="paging">Requested page.</param>
    /// <returns>The envelope.</returns>
    internal static ListResult<T> ToListResult<T>(PortfolioSnapshot snapshot, IReadOnlyList<T> matching, Paging paging)
    {
        IReadOnlyList<T> page = paging.Apply(matching);
        return new ListResult<T>(
            snapshot.AppState.File,
            snapshot.AppState.BaseCurrency,
            snapshot.CapturedAtUtc,
            snapshot.IsStale,
            matching.Count,
            paging.Offset,
            page.Count,
            page);
    }
}

/// <summary>Inclusive date range from the <c>from</c> and <c>to</c> arguments; a missing end is open.</summary>
/// <param name="From">First day to include.</param>
/// <param name="To">Last day to include.</param>
internal readonly record struct DateRange(DateOnly? From, DateOnly? To)
{
    /// <summary>Checks whether <paramref name="date"/> lies in the range.</summary>
    /// <param name="date">Date to check.</param>
    /// <returns><see langword="true"/> if it does.</returns>
    public bool Contains(DateOnly date) => (From is null || date >= From) && (To is null || date <= To);

    /// <summary>Checks whether the day of <paramref name="timestamp"/> lies in the range.</summary>
    /// <param name="timestamp">Timestamp to check; only its date part is used.</param>
    /// <returns><see langword="true"/> if it does.</returns>
    public bool Contains(DateTime timestamp) => Contains(DateOnly.FromDateTime(timestamp));
}

/// <summary>Validated <c>limit</c> and <c>offset</c> arguments.</summary>
internal readonly record struct Paging
{
    private Paging(int limit, int offset)
    {
        Limit = limit;
        Offset = offset;
    }

    /// <summary>Gets the maximum number of items to return.</summary>
    public int Limit { get; }

    /// <summary>Gets the number of matching items to skip.</summary>
    public int Offset { get; }

    /// <summary>Validates paging arguments; a <paramref name="limit"/> above <see cref="ToolArguments.MaxLimit"/> is reduced to it.</summary>
    /// <param name="limit">Requested page size.</param>
    /// <param name="offset">Requested number of items to skip.</param>
    /// <returns>The validated paging.</returns>
    /// <exception cref="McpException"><paramref name="limit"/> is below 1 or <paramref name="offset"/> is negative.</exception>
    public static Paging Create(int limit, int offset)
    {
        if (limit < 1)
        {
            throw new McpException($"limit must be between 1 and {ToolArguments.MaxLimit}.");
        }

        if (offset < 0)
        {
            throw new McpException("offset must be 0 or greater.");
        }

        return new Paging(Math.Min(limit, ToolArguments.MaxLimit), offset);
    }

    /// <summary>Returns the requested page of <paramref name="items"/>; empty if <see cref="Offset"/> is past the end.</summary>
    /// <typeparam name="T">Item type.</typeparam>
    /// <param name="items">All matching items, in output order.</param>
    /// <returns>The page.</returns>
    public IReadOnlyList<T> Apply<T>(IReadOnlyList<T> items) =>
        Offset >= items.Count ? [] : items.Skip(Offset).Take(Limit).ToList();
}
