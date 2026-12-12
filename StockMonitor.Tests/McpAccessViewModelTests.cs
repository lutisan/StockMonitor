using System.Globalization;
using System.Net;
using System.Net.Http;
using System.Net.Sockets;
using System.Runtime.InteropServices;
using ModelContextProtocol.Client;
using StockMonitor.Mcp;
using StockMonitor.Services;
using StockMonitor.Tests.Helpers;
using StockMonitor.ViewModels;

namespace StockMonitor.Tests;

/// <summary>
/// Tests for <see cref="McpAccessViewModel"/> with a real <see cref="McpServerHost"/>: access is off by default, turning
/// it on needs confirmation and persists, the access token protects the server, and failures are reported.
/// Assertions avoid language-specific text, because other tests switch the shared <see cref="LocalizationService"/>.
/// </summary>
public sealed class McpAccessViewModelTests : IAsyncLifetime
{
    private readonly TempTestDirectory _tempDir = new();
    private readonly FakeDialogService _dialogs = new();
    private readonly List<string> _statusMessages = [];
    private McpServerHost? _host;

    private string PrefsPath => _tempDir.FilePath("app_preferences.json");

    /// <inheritdoc />
    public Task InitializeAsync() => Task.CompletedTask;

    /// <inheritdoc />
    public async Task DisposeAsync()
    {
        if (_host is not null)
        {
            await _host.DisposeAsync();
        }

        _tempDir.Dispose();
    }

    private AppPreferencesService LoadPreferences() => new(PrefsPath, _tempDir.Path);

    private (McpAccessViewModel ViewModel, AppPreferencesService Preferences, McpServerOptions Options) Create(int? port = null)
    {
        AppPreferencesService preferences = LoadPreferences();
        McpServerOptions options = new() { Port = port ?? McpServerHostTests.GetFreePort() };
        _host = new McpServerHost(options, McpServerHostTests.CreateSnapshots(), "9.9.9", preferences.GetMcpToken);
        McpAccessViewModel viewModel = new(_host, options, preferences, _dialogs);
        viewModel.StatusMessageRequested += (_, message) => _statusMessages.Add(message);
        return (viewModel, preferences, options);
    }

    /// <summary>Verifies that without an earlier opt-in nothing listens, no token exists, and the indicator is hidden.</summary>
    [Fact]
    public async Task AccessIsOffByDefault_ServerDoesNotStart()
    {
        (McpAccessViewModel vm, AppPreferencesService preferences, _) = Create();

        await vm.StartIfEnabledAsync();

        Assert.False(vm.IsAccessEnabled);
        Assert.False(vm.IsRunning);
        Assert.False(_host!.IsRunning);
        Assert.Equal(string.Empty, vm.StatusText);
        Assert.False(vm.RegenerateTokenCommand.CanExecute(null));
        vm.ClientSetups[0].Command.Execute(null);
        Assert.Null(_dialogs.ClipboardText);
        Assert.Null(preferences.GetMcpToken());
        Assert.Equal(0, _dialogs.ConfirmationCount);
    }

    /// <summary>Verifies declining the privacy confirmation changes nothing.</summary>
    [Fact]
    public async Task TurnOn_Declined_LeavesAccessOff()
    {
        (McpAccessViewModel vm, AppPreferencesService preferences, _) = Create();
        _dialogs.ConfirmResult = false;

        await vm.ToggleAccessCommand.ExecuteAsync(null);

        Assert.Equal(1, _dialogs.ConfirmationCount);
        Assert.False(vm.IsAccessEnabled);
        Assert.False(_host!.IsRunning);
        Assert.False(LoadPreferences().IsMcpEnabled());
        Assert.Null(preferences.GetMcpToken());
        Assert.Empty(_statusMessages);
    }

    /// <summary>
    /// Verifies turning access on after confirmation starts a server that requires the new token and persists the
    /// choice, and turning it off (without a confirmation) stops the server and persists that too.
    /// </summary>
    [Fact]
    public async Task TurnOnThenOff_StartsTokenProtectedServer_AndPersistsChoice()
    {
        (McpAccessViewModel vm, AppPreferencesService preferences, McpServerOptions options) = Create();

        await vm.ToggleAccessCommand.ExecuteAsync(null);

        Assert.True(vm.IsAccessEnabled);
        Assert.True(vm.IsRunning);
        Assert.Contains($"127.0.0.1:{options.Port}", vm.StatusText);
        Assert.Contains(options.EndpointUrl, _dialogs.LastConfirmationMessage);
        Assert.True(LoadPreferences().IsMcpEnabled());
        string? token = preferences.GetMcpToken();
        Assert.NotNull(token);
        using (HttpResponseMessage anonymous = await McpServerHostTests.PostToolsListAsync(options.EndpointUrl, null))
        {
            Assert.Equal(HttpStatusCode.Unauthorized, anonymous.StatusCode);
        }

        await using (McpClient client = await McpServerHostTests.ConnectAsync(options.EndpointUrl, token))
        {
            Assert.NotEqual(true, (await client.CallToolAsync("get_app_state")).IsError);
        }

        await vm.ToggleAccessCommand.ExecuteAsync(null);

        Assert.False(vm.IsAccessEnabled);
        Assert.False(vm.IsRunning);
        Assert.False(_host!.IsRunning);
        Assert.Equal(string.Empty, vm.StatusText);
        Assert.False(LoadPreferences().IsMcpEnabled());
        Assert.Equal(1, _dialogs.ConfirmationCount);
        Assert.Equal(2, _statusMessages.Count);
    }

    /// <summary>Verifies an earlier opt-in starts the server at app startup without asking again.</summary>
    [Fact]
    public async Task StartIfEnabled_StartsServer_WhenAccessWasTurnedOnEarlier()
    {
        LoadPreferences().SetMcpEnabled(true);
        (McpAccessViewModel vm, AppPreferencesService preferences, _) = Create();

        await vm.StartIfEnabledAsync();

        Assert.True(vm.IsRunning);
        Assert.NotNull(preferences.GetMcpToken());
        Assert.Equal(0, _dialogs.ConfirmationCount);
    }

    /// <summary>Verifies a port conflict is shown in the indicator, and access stays on so the next start retries.</summary>
    [Fact]
    public async Task StartIfEnabled_ReportsUnavailablePort_AndKeepsAccessOn()
    {
        TcpListener blocker = new(IPAddress.Loopback, 0);
        blocker.Start();
        try
        {
            int port = ((IPEndPoint)blocker.LocalEndpoint).Port;
            LoadPreferences().SetMcpEnabled(true);
            (McpAccessViewModel vm, _, _) = Create(port);

            await vm.StartIfEnabledAsync();

            Assert.True(vm.IsAccessEnabled);
            Assert.False(vm.IsRunning);
            Assert.Contains(port.ToString(CultureInfo.InvariantCulture), vm.StatusText);
            Assert.DoesNotContain("127.0.0.1", vm.StatusText);
            Assert.NotEqual(string.Empty, vm.StatusToolTip);
            Assert.True(LoadPreferences().IsMcpEnabled());
        }
        finally
        {
            blocker.Stop();
        }
    }

    /// <summary>Verifies regenerating the token, after confirmation, locks out the old token and admits the new one.</summary>
    [Fact]
    public async Task RegenerateToken_LocksOutOldToken()
    {
        (McpAccessViewModel vm, AppPreferencesService preferences, McpServerOptions options) = Create();
        await vm.ToggleAccessCommand.ExecuteAsync(null);
        string? oldToken = preferences.GetMcpToken();

        vm.RegenerateTokenCommand.Execute(null);

        string? newToken = preferences.GetMcpToken();
        Assert.NotNull(newToken);
        Assert.NotEqual(oldToken, newToken);
        Assert.Contains("claude mcp remove stockmonitor --scope user", _dialogs.LastConfirmationMessage);
        using (HttpResponseMessage old = await McpServerHostTests.PostToolsListAsync(options.EndpointUrl, $"Bearer {oldToken}"))
        {
            Assert.Equal(HttpStatusCode.Unauthorized, old.StatusCode);
        }

        await using McpClient client = await McpServerHostTests.ConnectAsync(options.EndpointUrl, newToken);
        Assert.NotEqual(true, (await client.CallToolAsync("get_app_state")).IsError);
    }

    /// <summary>Verifies declining the regenerate confirmation keeps the token.</summary>
    [Fact]
    public async Task RegenerateToken_Declined_KeepsToken()
    {
        (McpAccessViewModel vm, AppPreferencesService preferences, _) = Create();
        await vm.ToggleAccessCommand.ExecuteAsync(null);
        string? token = preferences.GetMcpToken();
        _dialogs.ConfirmResult = false;

        vm.RegenerateTokenCommand.Execute(null);

        Assert.Equal(token, preferences.GetMcpToken());
    }

    /// <summary>
    /// Verifies the submenu offers every supported client and each entry copies that client's setup with the live
    /// endpoint and token, while the status message names the client and never repeats the token.
    /// </summary>
    [Fact]
    public async Task ClientSetups_CopyEachClientsSetupWithEndpointAndToken()
    {
        (McpAccessViewModel vm, AppPreferencesService preferences, McpServerOptions options) = Create();
        await vm.ToggleAccessCommand.ExecuteAsync(null);
        string? token = preferences.GetMcpToken();
        Assert.NotNull(token);

        Assert.Equal(
            new[] { "ClaudeCode", "ClaudeDesktop", "Antigravity", "GeminiCli", "Codex", "GitHubCopilot", "Other" },
            vm.ClientSetups.Select(i => i.Setup.Id));
        foreach (McpClientSetupItem item in vm.ClientSetups)
        {
            item.Command.Execute(null);

            Assert.Equal(item.Setup.Build(options.EndpointUrl, token), _dialogs.ClipboardText);
            Assert.Contains(options.EndpointUrl, _dialogs.ClipboardText);
            Assert.Contains(token, _dialogs.ClipboardText);
            Assert.Contains(item.DisplayName, _statusMessages[^1]);
            Assert.DoesNotContain(token, _statusMessages[^1]);
        }
    }

    /// <summary>Verifies a busy clipboard is reported in the status bar instead of crashing.</summary>
    [Fact]
    public async Task ClientSetups_ReportClipboardFailure()
    {
        (McpAccessViewModel vm, _, _) = Create();
        await vm.ToggleAccessCommand.ExecuteAsync(null);
        _dialogs.ClipboardError = new COMException("Clipboard is busy.");

        vm.ClientSetups[0].Command.Execute(null);

        Assert.Contains("Clipboard is busy.", _statusMessages[^1]);
        Assert.Null(_dialogs.ClipboardText);
    }
}

/// <summary>
/// Test double for <see cref="IFileDialogService"/> that answers confirmations and records the clipboard; file and
/// password dialogs are not used by <see cref="McpAccessViewModel"/> and throw.
/// </summary>
internal sealed class FakeDialogService : IFileDialogService
{
    public bool ConfirmResult { get; set; } = true;

    public int ConfirmationCount { get; private set; }

    public string LastConfirmationMessage { get; private set; } = string.Empty;

    public string? ClipboardText { get; private set; }

    public Exception? ClipboardError { get; set; }

    public bool ShowConfirmation(string title, string message, string confirmButtonText)
    {
        ConfirmationCount++;
        LastConfirmationMessage = message;
        return ConfirmResult;
    }

    public void CopyToClipboard(string text)
    {
        if (ClipboardError is not null)
        {
            throw ClipboardError;
        }

        ClipboardText = text;
    }

    public string? ShowOpenPortfolioFileDialog(string initialDirectory) => throw new NotSupportedException();

    public string? ShowSavePortfolioFileDialog(string initialDirectory, string defaultFileName) => throw new NotSupportedException();

    public UnsavedChangesChoice ShowUnsavedChangesPrompt(string documentName) => throw new NotSupportedException();

    public string? ShowEnterPasswordDialog(string fileName, bool isRetry = false) => throw new NotSupportedException();

    public PasswordChangeResult ShowManagePasswordDialog(bool hasExistingPassword, Func<string, bool>? verifyCurrentPassword = null) =>
        throw new NotSupportedException();

    public string? ShowOpenImportFileDialog(string filter, string? title = null) => throw new NotSupportedException();

    public ImportModeChoice ShowImportModeDialog(string fileName) => throw new NotSupportedException();

    public string? ShowSaveExportFileDialog(string defaultFileName, string filter, string defaultExtension, string? title = null) =>
        throw new NotSupportedException();

    public void ShowError(string title, string message) => throw new NotSupportedException();

    public void OpenUrlInExternalBrowser(string url) => throw new NotSupportedException();
}
