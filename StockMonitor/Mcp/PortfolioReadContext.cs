using StockMonitor.Models;

namespace StockMonitor.Mcp;

/// <summary>
/// Consistent view of the open portfolio handed to a reader by <c>MainViewModel.ReadDocumentWhenIdleAsync</c>.
/// Valid only during the synchronous read callback: readers copy what they need and keep no references.
/// </summary>
/// <param name="Document">The open, already recalculated document.</param>
/// <param name="History">Portfolio history points currently shown in the UI.</param>
/// <param name="FilePath">Full path of the opened file, or <see langword="null"/> for an unsaved document.</param>
/// <param name="IsEncrypted">Whether the opened file is password-protected.</param>
/// <param name="HasUnsavedChanges">Whether the document has changes that are not saved.</param>
/// <param name="BaseCurrency">Currency of all <c>*Base</c> amounts.</param>
/// <param name="StatusMessage">Current status-bar message.</param>
internal sealed record PortfolioReadContext(
    PortfolioDocument Document,
    IReadOnlyList<PortfolioHistoryPoint> History,
    string? FilePath,
    bool IsEncrypted,
    bool HasUnsavedChanges,
    string BaseCurrency,
    string StatusMessage);
