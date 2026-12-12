using ModelContextProtocol;

namespace StockMonitor.Mcp;

/// <summary>
/// Thrown when the portfolio cannot be read right now (not loaded yet, busy, or shutting down).
/// Derives from <see cref="McpException"/>, so the MCP server reports <see cref="Exception.Message"/> to the MCP client
/// as a tool error. Messages must therefore never contain portfolio data, paths, or secrets.
/// </summary>
public sealed class PortfolioUnavailableException : McpException
{
    /// <summary>Initializes a new instance of the <see cref="PortfolioUnavailableException"/> class.</summary>
    /// <param name="message">Explanation safe to show to an AI assistant.</param>
    public PortfolioUnavailableException(string message)
        : base(message)
    {
    }

    /// <summary>Initializes a new instance of the <see cref="PortfolioUnavailableException"/> class.</summary>
    /// <param name="message">Explanation safe to show to an AI assistant.</param>
    /// <param name="innerException">The underlying cause.</param>
    public PortfolioUnavailableException(string message, Exception innerException)
        : base(message, innerException)
    {
    }
}
