using System.IO;
using System.Net;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using ModelContextProtocol.Protocol;
using StockMonitor.Mcp.Tools;

namespace StockMonitor.Mcp;

/// <summary>
/// Runs the embedded MCP server: Kestrel on <c>127.0.0.1</c>, Streamable HTTP (stateless) at
/// <see cref="McpServerOptions.EndpointPath"/>, serving read-only StockMonitor tools to Claude.
/// </summary>
internal sealed class McpServerHost : IAsyncDisposable
{
    /// <summary>Instructions sent to the MCP client during initialization; Claude reads them before using the tools.</summary>
    internal const string ServerInstructions =
        "StockMonitor is the user's personal stock and ETF portfolio tracker (broker: XTB). " +
        "These tools read the portfolio currently open in the running app; they never change it. " +
        "Amounts ending in 'Base' are in the base currency reported by get_app_state; amounts ending in 'Native' are in " +
        "the instrument's own trading currency; amounts ending in 'Eur' are in the broker account currency (EUR). " +
        "Market prices are as of the last sync shown in lastMarketSyncUtc. " +
        "If isStale is true, the app was busy and the data is from capturedAtUtc. " +
        "List results are paged: when totalCount is larger than offset + returnedCount, call again with a higher offset. " +
        "Date arguments use the yyyy-MM-dd format.";

    private readonly McpServerOptions _options;
    private readonly PortfolioSnapshotService _snapshotService;
    private readonly string _appVersion;
    private readonly SemaphoreSlim _lifecycleLock = new(1, 1);
    private WebApplication? _app;

    /// <summary>Initializes a new instance of the <see cref="McpServerHost"/> class.</summary>
    /// <param name="options">Port and endpoint settings.</param>
    /// <param name="snapshotService">Source of portfolio data for the tools.</param>
    /// <param name="appVersion">StockMonitor version reported to MCP clients.</param>
    public McpServerHost(McpServerOptions options, PortfolioSnapshotService snapshotService, string appVersion)
    {
        _options = options ?? throw new ArgumentNullException(nameof(options));
        _snapshotService = snapshotService ?? throw new ArgumentNullException(nameof(snapshotService));
        _appVersion = string.IsNullOrWhiteSpace(appVersion) ? "unknown" : appVersion;
    }

    /// <summary>Gets a value indicating whether the server is listening.</summary>
    public bool IsRunning => Volatile.Read(ref _app) is not null;

    /// <summary>Gets the URL MCP clients connect to.</summary>
    public string EndpointUrl => _options.EndpointUrl;

    /// <summary>Starts listening. Does nothing if already running.</summary>
    /// <param name="cancellationToken">Cancels startup.</param>
    /// <returns>A task that completes when the server is listening.</returns>
    /// <exception cref="IOException">The port is already in use.</exception>
    public async Task StartAsync(CancellationToken cancellationToken = default)
    {
        await _lifecycleLock.WaitAsync(cancellationToken).ConfigureAwait(false);
        try
        {
            if (_app is not null)
            {
                return;
            }

            WebApplication app = Build();
            try
            {
                await app.StartAsync(cancellationToken).ConfigureAwait(false);
            }
            catch
            {
                await app.DisposeAsync().ConfigureAwait(false);
                throw;
            }

            Volatile.Write(ref _app, app);
        }
        finally
        {
            _lifecycleLock.Release();
        }
    }

    /// <summary>Stops listening and releases the port. Does nothing if not running.</summary>
    /// <param name="cancellationToken">Ends graceful shutdown early.</param>
    /// <returns>A task that completes when the server has stopped.</returns>
    public async Task StopAsync(CancellationToken cancellationToken = default)
    {
        await _lifecycleLock.WaitAsync(CancellationToken.None).ConfigureAwait(false);
        try
        {
            WebApplication? app = Interlocked.Exchange(ref _app, null);
            if (app is null)
            {
                return;
            }

            try
            {
                await app.StopAsync(cancellationToken).ConfigureAwait(false);
            }
            finally
            {
                await app.DisposeAsync().ConfigureAwait(false);
            }
        }
        finally
        {
            _lifecycleLock.Release();
        }
    }

    /// <inheritdoc />
    public async ValueTask DisposeAsync()
    {
        await StopAsync().ConfigureAwait(false);
        _lifecycleLock.Dispose();
    }

    private WebApplication Build()
    {
        WebApplicationBuilder builder = WebApplication.CreateSlimBuilder(new WebApplicationOptions
        {
            ContentRootPath = AppContext.BaseDirectory,
            ApplicationName = typeof(McpServerHost).Assembly.GetName().Name
        });

        // StockMonitor is a GUI app with no console. Warnings go to the debugger output window.
        builder.Logging.ClearProviders();
        builder.Logging.AddDebug();
        builder.Logging.SetMinimumLevel(LogLevel.Warning);

        // Explicit loopback binding; ignores ASPNETCORE_URLS and similar settings.
        int port = _options.Port;
        builder.WebHost.ConfigureKestrel(kestrel => kestrel.Listen(IPAddress.Loopback, port));

        builder.Services.AddSingleton(_snapshotService);
        builder.Services
            .AddMcpServer(server =>
            {
                server.ServerInfo = new Implementation { Name = "StockMonitor", Version = _appVersion };
                server.ServerInstructions = ServerInstructions;
            })
            .WithHttpTransport(http => http.Stateless = true)
            .WithTools<AppStateTools>()
            .WithTools<PortfolioTools>()
            .WithTools<CashTools>()
            .WithTools<DividendTools>()
            .WithTools<ReferenceDataTools>();

        WebApplication app = builder.Build();

        app.Use(async (context, next) =>
        {
            string? rejection = McpRequestGuard.GetRejectionReason(context.Request, port);
            if (rejection is not null)
            {
                context.Response.StatusCode = StatusCodes.Status403Forbidden;
                await context.Response.WriteAsync(rejection, context.RequestAborted).ConfigureAwait(false);
                return;
            }

            await next(context).ConfigureAwait(false);
        });

        app.MapMcp(McpServerOptions.EndpointPath);
        return app;
    }
}
