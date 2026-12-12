using System.Windows.Threading;
using StockMonitor.ViewModels;

namespace StockMonitor.Mcp;

/// <summary>Gives the MCP server consistent, thread-safe read access to the open portfolio.</summary>
internal interface IPortfolioReadSource
{
    /// <summary>
    /// Waits until no operation is changing the document, then calls <paramref name="read"/> with a consistent view.
    /// </summary>
    /// <typeparam name="T">Result type; must not keep references to document objects.</typeparam>
    /// <param name="read">Copies the needed data out of the context.</param>
    /// <param name="cancellationToken">Cancels the wait.</param>
    /// <returns>The value returned by <paramref name="read"/>.</returns>
    Task<T> ReadWhenIdleAsync<T>(Func<PortfolioReadContext, T> read, CancellationToken cancellationToken);
}

/// <summary>
/// <see cref="IPortfolioReadSource"/> for the running app: marshals each read to the WPF UI thread,
/// where <see cref="MainViewModel"/> owns the document.
/// </summary>
/// <param name="viewModel">The application view model.</param>
/// <param name="dispatcher">Dispatcher of the UI thread.</param>
internal sealed class DispatcherPortfolioReadSource(MainViewModel viewModel, Dispatcher dispatcher) : IPortfolioReadSource
{
    /// <inheritdoc />
    public Task<T> ReadWhenIdleAsync<T>(Func<PortfolioReadContext, T> read, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(read);

        // Background priority keeps user input and rendering ahead of MCP reads.
        return dispatcher
            .InvokeAsync(
                () => viewModel.ReadDocumentWhenIdleAsync(read, cancellationToken),
                DispatcherPriority.Background,
                cancellationToken)
            .Task
            .Unwrap();
    }
}
