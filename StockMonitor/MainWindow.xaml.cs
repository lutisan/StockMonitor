using System.ComponentModel;
using System.Windows;
using StockMonitor.Services;
using StockMonitor.ViewModels;

namespace StockMonitor;

/// <summary>
/// Main window hosting the Syncfusion <c>MenuAdv</c> bar and 5 Syncfusion portfolio tabs. All commands and state are bound via <see cref="MainViewModel"/>.
/// </summary>
public partial class MainWindow : Window
{
    private readonly MainViewModel _viewModel;
    private readonly McpAccessViewModel _mcpAccess;
    private bool _isClosingConfirmed;

    /// <summary>
    /// Initializes a new instance of the <see cref="MainWindow"/> class and binds its <see cref="FrameworkElement.DataContext"/>.
    /// </summary>
    /// <param name="viewModel">The main portfolio view model.</param>
    /// <param name="mcpAccess">MCP server commands and status, bound by the File > MCP server submenu and the status-bar indicator.</param>
    public MainWindow(MainViewModel viewModel, McpAccessViewModel mcpAccess)
    {
        InitializeComponent();
        _viewModel = viewModel;
        _mcpAccess = mcpAccess;
        DataContext = viewModel;
        McpAccessMenu.DataContext = mcpAccess;
        McpStatusIndicator.DataContext = mcpAccess;
        mcpAccess.StatusMessageRequested += OnMcpStatusMessageRequested;
        Closing += OnWindowClosing;
        Closed += OnWindowClosed;
    }

    private void OnMcpStatusMessageRequested(object? sender, string message)
    {
        _viewModel.StatusMessage = message;
    }

    private void ExitMenuItem_Click(object sender, RoutedEventArgs e)
    {
        Close();
    }

    private void OnWindowClosing(object? sender, CancelEventArgs e)
    {
        if (_isClosingConfirmed || !_viewModel.IsDirty)
        {
            return;
        }

        UnsavedChangesChoice choice = _viewModel.PromptUnsavedChanges();
        if (choice == UnsavedChangesChoice.Discard)
        {
            _isClosingConfirmed = true;
            return;
        }

        e.Cancel = true;
        if (choice == UnsavedChangesChoice.Save)
        {
            _ = SaveAndCloseAsync();
        }
    }

    private void OnWindowClosed(object? sender, EventArgs e)
    {
        _mcpAccess.StatusMessageRequested -= OnMcpStatusMessageRequested;
        _viewModel.ClearEncryptionKey();
    }

    private async Task SaveAndCloseAsync()
    {
        if (await _viewModel.SaveCurrentDocumentAsync())
        {
            _isClosingConfirmed = true;
            _ = Dispatcher.BeginInvoke(Close);
        }
    }
}
