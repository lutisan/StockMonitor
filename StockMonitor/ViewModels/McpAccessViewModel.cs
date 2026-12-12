using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Runtime.InteropServices;
using System.Windows.Input;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using StockMonitor.Mcp;
using StockMonitor.Services;

namespace StockMonitor.ViewModels;

/// <summary>
/// The MCP server that lets AI assistants (for example Claude, Gemini or Codex) read the open portfolio: the
/// <c>File &gt; MCP server</c> commands and the status-bar indicator. The server is off until the user turns it on,
/// and the choice persists across restarts.
/// </summary>
/// <remarks>
/// Kept apart from <see cref="MainViewModel"/> on purpose: the MCP server reads the portfolio through
/// <see cref="MainViewModel"/>, so <see cref="MainViewModel"/> cannot depend on the server without a dependency cycle.
/// </remarks>
public sealed partial class McpAccessViewModel : ObservableObject
{
    private static readonly TimeSpan GracefulStopTimeout = TimeSpan.FromSeconds(2);

    private readonly McpServerHost _host;
    private readonly McpServerOptions _options;
    private readonly AppPreferencesService _preferences;
    private readonly IFileDialogService _dialogs;
    private readonly LocalizationService _loc = LocalizationService.Instance;
    private Exception? _startError;

    /// <summary>Whether the server is turned on (persisted); it may still have failed to start.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(ToggleHeader), nameof(StatusText), nameof(StatusToolTip))]
    [NotifyCanExecuteChangedFor(nameof(RegenerateTokenCommand))]
    private bool _isAccessEnabled;

    /// <summary>Whether the server is listening.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(StatusText), nameof(StatusToolTip))]
    private bool _isRunning;

    /// <summary>Initializes a new instance of the <see cref="McpAccessViewModel"/> class.</summary>
    /// <param name="host">The MCP server.</param>
    /// <param name="options">Port settings, shown in the status bar and the copied client setup.</param>
    /// <param name="preferences">Persists the on/off choice and the access token.</param>
    /// <param name="dialogs">Confirmation dialogs and the clipboard.</param>
    internal McpAccessViewModel(
        McpServerHost host,
        McpServerOptions options,
        AppPreferencesService preferences,
        IFileDialogService dialogs)
    {
        _host = host ?? throw new ArgumentNullException(nameof(host));
        _options = options ?? throw new ArgumentNullException(nameof(options));
        _preferences = preferences ?? throw new ArgumentNullException(nameof(preferences));
        _dialogs = dialogs ?? throw new ArgumentNullException(nameof(dialogs));
        _isAccessEnabled = preferences.IsMcpEnabled();
        ClientSetups = McpClientSetup.All.Select(setup => new McpClientSetupItem(setup, CopyClientSetup)).ToList();
        _loc.PropertyChanged += (_, _) => RefreshText();
    }

    /// <summary>Raised with a localized message for the main status bar after a command completes.</summary>
    public event EventHandler<string>? StatusMessageRequested;

    /// <summary>Gets the entries of the <c>Copy client setup</c> submenu, one per supported MCP client.</summary>
    public IReadOnlyList<McpClientSetupItem> ClientSetups { get; }

    /// <summary>Gets the header of the on/off menu item, which names the action it performs.</summary>
    public string ToggleHeader => _loc.Get(IsAccessEnabled ? "Menu_McpDisable" : "Menu_McpEnable");

    /// <summary>Gets the status-bar indicator text; empty when the server is off.</summary>
    public string StatusText
    {
        get
        {
            if (!IsAccessEnabled)
            {
                return string.Empty;
            }

            if (IsRunning)
            {
                return Format("Status_McpRunning", $"{McpServerOptions.BindAddress}:{_options.Port}");
            }

            return _startError switch
            {
                IOException => Format("Status_McpUnavailable", _options.Port),
                not null => _loc.Get("Status_McpFailed"),
                null => _loc.Get("Status_McpStarting")
            };
        }
    }

    /// <summary>Gets the indicator's tooltip, explaining the state and, after a failure, what to do.</summary>
    public string StatusToolTip
    {
        get
        {
            if (!IsAccessEnabled)
            {
                return string.Empty;
            }

            string text = IsRunning
                ? Format("Tip_McpRunning", _options.EndpointUrl)
                : _startError switch
                {
                    IOException ex => Format("Tip_McpUnavailable", _options.Port, ex.Message),
                    { } ex => Format("Tip_McpFailed", ex.Message),
                    null => _loc.Get("Status_McpStarting")
                };

            return _options.ConfigurationWarning is null ? text : $"{text}\n{_options.ConfigurationWarning}";
        }
    }

    /// <summary>Starts the server at app startup if the user turned it on earlier. Never throws.</summary>
    /// <returns>A task that completes when the server is listening or has failed to start.</returns>
    public async Task StartIfEnabledAsync()
    {
        if (!IsAccessEnabled)
        {
            return;
        }

        _preferences.GetOrCreateMcpToken();
        await StartServerAsync();
    }

    /// <summary>Turns the server off, or, after the user confirms what AI assistants will be able to read, on.</summary>
    [RelayCommand]
    private async Task ToggleAccessAsync()
    {
        if (IsAccessEnabled)
        {
            _preferences.SetMcpEnabled(false);
            IsAccessEnabled = false;
            await StopServerAsync();
            RequestStatus(_loc.Get("Msg_McpDisabled"));
            return;
        }

        bool confirmed = _dialogs.ShowConfirmation(
            _loc.Get("Dlg_McpEnableTitle"),
            Format("Dlg_McpEnablePrompt", _options.EndpointUrl),
            _loc.Get("Btn_McpEnable"));
        if (!confirmed)
        {
            return;
        }

        _preferences.GetOrCreateMcpToken();
        _preferences.SetMcpEnabled(true);
        IsAccessEnabled = true;
        await StartServerAsync();
        RequestStatus(IsRunning
            ? Format("Msg_McpEnabled", _options.EndpointUrl)
            : Format("Msg_McpNotRunning", _startError?.Message ?? string.Empty));
    }

    /// <summary>Replaces the access token after confirmation; clients using the old token lose access at once.</summary>
    [RelayCommand(CanExecute = nameof(IsAccessEnabled))]
    private void RegenerateToken()
    {
        bool confirmed = _dialogs.ShowConfirmation(
            _loc.Get("Dlg_McpRegenerateTitle"),
            Format("Dlg_McpRegeneratePrompt", McpClientSetup.ServerName),
            _loc.Get("Btn_McpRegenerate"));
        if (!confirmed)
        {
            return;
        }

        _preferences.RegenerateMcpToken();
        RequestStatus(_loc.Get("Msg_McpTokenRegenerated"));
    }

    /// <summary>Copies a client's setup, including the access token, to the clipboard. Does nothing while the server is off.</summary>
    /// <param name="setup">The client.</param>
    private void CopyClientSetup(McpClientSetup setup)
    {
        if (!IsAccessEnabled)
        {
            return;
        }

        string text = setup.Build(_options.EndpointUrl, _preferences.GetOrCreateMcpToken());
        try
        {
            _dialogs.CopyToClipboard(text);
            McpClientSetupItem item = ClientSetups.First(i => i.Setup == setup);
            RequestStatus(Format("Msg_McpSetupCopied", item.DisplayName, item.ToolTip));
        }
        catch (ExternalException ex)
        {
            RequestStatus(Format("Msg_McpCopyFailed", ex.Message));
        }
    }

    private async Task StartServerAsync()
    {
        _startError = null;
        RefreshText();
        try
        {
            await _host.StartAsync();
        }
        catch (Exception ex)
        {
            // Port in use or similar: the app keeps running without the server, and the indicator says why.
            _startError = ex;
            Debug.WriteLine($"[MCP] Server not started on {_host.EndpointUrl}: {ex.Message}");
        }

        IsRunning = _host.IsRunning;
        RefreshText();
    }

    private async Task StopServerAsync()
    {
        try
        {
            using CancellationTokenSource graceful = new(GracefulStopTimeout);
            await _host.StopAsync(graceful.Token);
        }
        catch (Exception ex)
        {
            Debug.WriteLine($"[MCP] Error while stopping the server: {ex.Message}");
        }

        _startError = null;
        IsRunning = _host.IsRunning;
        RefreshText();
    }

    private void RequestStatus(string message) => StatusMessageRequested?.Invoke(this, message);

    private void RefreshText()
    {
        OnPropertyChanged(nameof(ToggleHeader));
        OnPropertyChanged(nameof(StatusText));
        OnPropertyChanged(nameof(StatusToolTip));
        foreach (McpClientSetupItem item in ClientSetups)
        {
            item.Refresh();
        }
    }

    private string Format(string key, params object[] args) =>
        string.Format(CultureInfo.CurrentCulture, _loc.Get(key), args);
}

/// <summary>One entry of the <c>File &gt; MCP server &gt; Copy client setup</c> submenu.</summary>
public sealed class McpClientSetupItem : ObservableObject
{
    /// <summary>Initializes a new instance of the <see cref="McpClientSetupItem"/> class.</summary>
    /// <param name="setup">The client.</param>
    /// <param name="copy">Copies the client's setup.</param>
    internal McpClientSetupItem(McpClientSetup setup, Action<McpClientSetup> copy)
    {
        Setup = setup;
        Command = new RelayCommand(() => copy(setup));
    }

    /// <summary>Gets the menu text: the product name, or a localized name for the generic entry.</summary>
    public string DisplayName => Setup.ProductName ?? LocalizationService.Instance.Get($"Menu_McpSetup_{Setup.Id}");

    /// <summary>Gets where to run or paste the copied text.</summary>
    public string ToolTip => LocalizationService.Instance.Get($"Tip_McpSetup_{Setup.Id}");

    /// <summary>Gets the command that copies the setup.</summary>
    public ICommand Command { get; }

    /// <summary>Gets the client.</summary>
    internal McpClientSetup Setup { get; }

    /// <summary>Re-reads the localized texts after a language change.</summary>
    internal void Refresh()
    {
        OnPropertyChanged(nameof(DisplayName));
        OnPropertyChanged(nameof(ToolTip));
    }
}
