using System.IO;
using System.Net;
using System.Net.Http;
using System.Net.Sockets;
using System.Text;
using System.Text.Json;
using Microsoft.AspNetCore.Http;
using ModelContextProtocol.Client;
using ModelContextProtocol.Protocol;
using StockMonitor.Mcp;

namespace StockMonitor.Tests;

/// <summary>
/// End-to-end tests for <see cref="McpServerHost"/>: a real Kestrel server on a free loopback port, called through the
/// MCP SDK's own HTTP client, plus unit tests for <see cref="McpRequestGuard"/>.
/// </summary>
public sealed class McpServerHostTests
{
    /// <summary>Access token the test hosts expect unless a test supplies its own.</summary>
    internal const string TestToken = "test-token-0123456789abcdefghijklmnopqrstuv";

    /// <summary>Returns a loopback port that was free a moment ago.</summary>
    internal static int GetFreePort()
    {
        TcpListener listener = new(IPAddress.Loopback, 0);
        listener.Start();
        int port = ((IPEndPoint)listener.LocalEndpoint).Port;
        listener.Stop();
        return port;
    }

    /// <summary>Creates a snapshot service over <paramref name="source"/>.</summary>
    /// <param name="source">Portfolio source; defaults to an idle <see cref="FakePortfolioReadSource"/>.</param>
    /// <param name="waitTimeout">How long a tool waits for a busy app; defaults to the production value.</param>
    internal static PortfolioSnapshotService CreateSnapshots(FakePortfolioReadSource? source = null, TimeSpan? waitTimeout = null) =>
        new(
            source ?? new FakePortfolioReadSource(),
            TimeProvider.System,
            "9.9.9",
            waitTimeout ?? PortfolioSnapshotService.DefaultWaitTimeout);

    /// <summary>Starts a host on a free port.</summary>
    /// <param name="source">Portfolio source; defaults to an idle <see cref="FakePortfolioReadSource"/>.</param>
    /// <param name="port">Port to listen on; defaults to a free one.</param>
    /// <param name="waitTimeout">
    /// How long a tool waits for a busy app. Only the busy-app test should shorten it: the first read in a freshly built
    /// test process can take a few hundred milliseconds, and a short timeout then reports an idle app as busy.
    /// </param>
    /// <param name="tokenProvider">Supplies the expected access token; defaults to <see cref="TestToken"/>.</param>
    private static async Task<McpServerHost> StartHostAsync(
        FakePortfolioReadSource? source = null,
        int? port = null,
        TimeSpan? waitTimeout = null,
        Func<string?>? tokenProvider = null)
    {
        McpServerHost host = new(
            new McpServerOptions { Port = port ?? GetFreePort() },
            CreateSnapshots(source, waitTimeout),
            "9.9.9",
            tokenProvider ?? (() => TestToken));
        await host.StartAsync();
        return host;
    }

    private static Task<McpClient> ConnectAsync(McpServerHost host) => ConnectAsync(host.EndpointUrl, TestToken);

    /// <summary>Connects the SDK client, sending <paramref name="token"/> as a bearer token.</summary>
    /// <param name="endpointUrl">Server URL.</param>
    /// <param name="token">Access token.</param>
    internal static Task<McpClient> ConnectAsync(string endpointUrl, string token) =>
        McpClient.CreateAsync(new HttpClientTransport(new HttpClientTransportOptions
        {
            Endpoint = new Uri(endpointUrl),
            TransportMode = HttpTransportMode.StreamableHttp,
            AdditionalHeaders = new Dictionary<string, string> { ["Authorization"] = $"Bearer {token}" }
        }));

    /// <summary>Sends a raw <c>tools/list</c> request, as a client that bypasses the SDK would.</summary>
    /// <param name="endpointUrl">Server URL.</param>
    /// <param name="authorization">Value of the <c>Authorization</c> header, or <see langword="null"/> for none.</param>
    /// <returns>The response.</returns>
    internal static async Task<HttpResponseMessage> PostToolsListAsync(string endpointUrl, string? authorization)
    {
        using HttpClient http = new();
        using HttpRequestMessage request = new(HttpMethod.Post, endpointUrl)
        {
            Content = new StringContent(
                """{"jsonrpc":"2.0","id":1,"method":"tools/list"}""", Encoding.UTF8, "application/json")
        };
        request.Headers.Accept.ParseAdd("application/json");
        request.Headers.Accept.ParseAdd("text/event-stream");
        if (authorization is not null)
        {
            request.Headers.TryAddWithoutValidation("Authorization", authorization);
        }

        return await http.SendAsync(request);
    }

    /// <summary>Verifies the server identifies itself, sends instructions, and lists get_app_state as read-only.</summary>
    [Fact]
    public async Task ListTools_ExposesGetAppStateAsReadOnly()
    {
        await using McpServerHost host = await StartHostAsync();
        await using McpClient client = await ConnectAsync(host);

        IList<McpClientTool> tools = await client.ListToolsAsync();

        McpClientTool tool = Assert.Single(tools, t => t.Name == "get_app_state");
        Assert.True(tool.ProtocolTool.Annotations?.ReadOnlyHint);
        Assert.False(tool.ProtocolTool.Annotations?.DestructiveHint);
        Assert.NotNull(client.ServerInfo);
        Assert.Equal("StockMonitor", client.ServerInfo.Name);
        Assert.Equal("9.9.9", client.ServerInfo.Version);
        Assert.Contains("'Base'", client.ServerInstructions ?? string.Empty);
    }

    /// <summary>Verifies get_app_state returns camelCase JSON with the open file and base currency.</summary>
    [Fact]
    public async Task CallGetAppState_ReturnsStateJson()
    {
        await using McpServerHost host = await StartHostAsync();
        await using McpClient client = await ConnectAsync(host);

        CallToolResult result = await client.CallToolAsync("get_app_state");

        Assert.NotEqual(true, result.IsError);
        Assert.NotNull(result.StructuredContent);
        string json = Assert.IsType<TextContentBlock>(Assert.Single(result.Content)).Text;
        using JsonDocument doc = JsonDocument.Parse(json);
        JsonElement state = doc.RootElement.GetProperty("state");
        Assert.Equal(@"C:\data\portfolio.json", state.GetProperty("file").GetString());
        Assert.Equal("EUR", state.GetProperty("baseCurrency").GetString());
        Assert.True(state.GetProperty("isEncrypted").GetBoolean());
        Assert.Equal(2, state.GetProperty("openLots").GetInt32());
        Assert.False(doc.RootElement.GetProperty("isStale").GetBoolean());
    }

    /// <summary>Verifies a busy app is reported to the client as a tool error, not a protocol failure.</summary>
    [Fact]
    public async Task CallGetAppState_ReturnsToolError_WhenAppIsBusy()
    {
        await using McpServerHost host = await StartHostAsync(
            new FakePortfolioReadSource { IsBusy = true }, waitTimeout: TimeSpan.FromMilliseconds(200));
        await using McpClient client = await ConnectAsync(host);

        CallToolResult result = await client.CallToolAsync("get_app_state");

        Assert.True(result.IsError);
        string message = Assert.IsType<TextContentBlock>(Assert.Single(result.Content)).Text;
        Assert.Contains("busy", message, StringComparison.OrdinalIgnoreCase);
    }

    /// <summary>
    /// Verifies every tool over Streamable HTTP with the SDK client: exactly the eight version-1 tools are listed, all
    /// marked read-only and non-destructive; each call binds its arguments (string, number, and boolean) and returns
    /// JSON as text and structured content; and an invalid argument comes back as a tool error naming the valid values.
    /// </summary>
    [Fact]
    public async Task AllTools_AreListedAsReadOnly_AndCallableThroughSdkClient()
    {
        await using McpServerHost host = await StartHostAsync();
        await using McpClient client = await ConnectAsync(host);

        IList<McpClientTool> tools = await client.ListToolsAsync();

        string[] expectedNames =
        [
            "get_app_state", "get_portfolio", "get_portfolio_history", "list_cash_operations",
            "list_dividends", "list_tax_rules", "list_ticker_mappings", "resolve_ticker"
        ];
        Assert.Equal(expectedNames.Order(StringComparer.Ordinal), tools.Select(t => t.Name).Order(StringComparer.Ordinal));
        Assert.All(tools, tool =>
        {
            Assert.True(tool.ProtocolTool.Annotations?.ReadOnlyHint, $"{tool.Name} is not marked read-only.");
            Assert.False(tool.ProtocolTool.Annotations?.DestructiveHint, $"{tool.Name} is not marked non-destructive.");
        });

        async Task<JsonElement> CallAsync(string name, Dictionary<string, object?>? arguments = null)
        {
            CallToolResult result = await client.CallToolAsync(name, arguments);
            string text = Assert.IsType<TextContentBlock>(Assert.Single(result.Content)).Text;
            Assert.True(result.IsError != true, $"{name} returned a tool error: {text}");
            Assert.NotNull(result.StructuredContent);
            using JsonDocument doc = JsonDocument.Parse(text);
            return doc.RootElement.Clone();
        }

        static void AssertEnvelope(JsonElement result)
        {
            Assert.Equal(@"C:\data\portfolio.json", result.GetProperty("file").GetString());
            Assert.Equal("EUR", result.GetProperty("baseCurrency").GetString());
            Assert.False(result.GetProperty("isStale").GetBoolean());
        }

        static string[] Tickers(JsonElement items) =>
            items.EnumerateArray().Select(i => i.GetProperty("ticker").GetString()!).ToArray();

        JsonElement appState = await CallAsync("get_app_state");
        Assert.Equal("EUR", appState.GetProperty("state").GetProperty("baseCurrency").GetString());
        Assert.Equal(1, appState.GetProperty("state").GetProperty("closedLots").GetInt32());

        JsonElement portfolio = await CallAsync("get_portfolio", new() { ["status"] = "open" });
        AssertEnvelope(portfolio);
        Assert.Equal(2, portfolio.GetProperty("summary").GetProperty("openLotsCount").GetInt32());
        Assert.Equal(2, portfolio.GetProperty("totalLotCount").GetInt32());
        Assert.Equal(new[] { "AAPL.US", "SXR8.DE" }, Tickers(portfolio.GetProperty("lots")));

        JsonElement history = await CallAsync("get_portfolio_history", new() { ["interval"] = "monthly" });
        AssertEnvelope(history);
        Assert.Equal("monthly", history.GetProperty("interval").GetString());
        JsonElement monthEnd = Assert.Single(history.GetProperty("items").EnumerateArray());
        Assert.Equal("2025-01-02", monthEnd.GetProperty("date").GetString());
        Assert.Equal(2100m, monthEnd.GetProperty("totalPortfolioValueBase").GetDecimal());

        JsonElement cash = await CallAsync("list_cash_operations", new() { ["type"] = "deposit" });
        AssertEnvelope(cash);
        JsonElement deposit = Assert.Single(cash.GetProperty("items").EnumerateArray());
        Assert.Equal("Deposit", deposit.GetProperty("type").GetString());
        Assert.Equal(2000m, deposit.GetProperty("amountBase").GetDecimal());

        JsonElement dividends = await CallAsync("list_dividends", new() { ["year"] = 2025, ["limit"] = 10 });
        AssertEnvelope(dividends);
        Assert.Equal(1, dividends.GetProperty("totalCount").GetInt32());
        JsonElement yearTotal = Assert.Single(dividends.GetProperty("yearTotals").EnumerateArray());
        Assert.Equal(2025, yearTotal.GetProperty("year").GetInt32());
        Assert.Equal(10.2m, yearTotal.GetProperty("netBase").GetDecimal());

        JsonElement taxRules = await CallAsync("list_tax_rules", new() { ["countryCode"] = "us" });
        AssertEnvelope(taxRules);
        JsonElement usRule = Assert.Single(taxRules.GetProperty("items").EnumerateArray());
        Assert.Equal("US", usRule.GetProperty("countryCode").GetString());
        Assert.Equal(15m, usRule.GetProperty("appliedRatePercent").GetDecimal());

        JsonElement mappings = await CallAsync("list_ticker_mappings", new() { ["manualOnly"] = true });
        AssertEnvelope(mappings);
        Assert.Equal(new[] { "AAPL.US" }, Tickers(mappings.GetProperty("items")));

        JsonElement resolved = await CallAsync("resolve_ticker", new() { ["ticker"] = "CEZ.CZ" });
        Assert.Equal("CEZ.PR", resolved.GetProperty("yahooSymbol").GetString());
        Assert.Equal("CZK", resolved.GetProperty("currency").GetString());
        Assert.Equal("inferred", resolved.GetProperty("source").GetString());

        CallToolResult invalid = await client.CallToolAsync(
            "get_portfolio", new Dictionary<string, object?> { ["status"] = "pending" });

        Assert.True(invalid.IsError);
        string error = Assert.IsType<TextContentBlock>(Assert.Single(invalid.Content)).Text;
        Assert.Contains("Unknown status 'pending'", error);
        Assert.Contains("all, open, closed", error);
    }

    /// <summary>Verifies that browser-style requests from another site are refused before reaching MCP.</summary>
    /// <param name="headerName">Header to set.</param>
    /// <param name="headerValue">Hostile header value.</param>
    [Theory]
    [InlineData("Origin", "https://evil.example")]
    [InlineData("Origin", "null")]
    [InlineData("Host", "evil.example")]
    public async Task HostileRequests_AreRejectedWith403(string headerName, string headerValue)
    {
        await using McpServerHost host = await StartHostAsync();
        using HttpClient http = new();
        using HttpRequestMessage request = new(HttpMethod.Post, host.EndpointUrl)
        {
            Content = new StringContent(
                """{"jsonrpc":"2.0","id":1,"method":"tools/list"}""", Encoding.UTF8, "application/json")
        };
        request.Headers.Accept.ParseAdd("application/json");
        request.Headers.Accept.ParseAdd("text/event-stream");
        if (headerName == "Host")
        {
            request.Headers.Host = headerValue;
        }
        else
        {
            request.Headers.Add(headerName, headerValue);
        }

        using HttpResponseMessage response = await http.SendAsync(request);

        Assert.Equal(HttpStatusCode.Forbidden, response.StatusCode);
    }

    /// <summary>
    /// Verifies a local client without the right bearer token is refused with 401 and a Bearer challenge, before MCP
    /// sees the request.
    /// </summary>
    /// <param name="authorization">Authorization header sent, or null for none.</param>
    [Theory]
    [InlineData(null)]
    [InlineData("Bearer wrong-token")]
    [InlineData("Bearer " + TestToken + "x")]
    [InlineData("Bearer")]
    [InlineData("Basic " + TestToken)]
    [InlineData(TestToken)]
    public async Task RequestsWithoutValidToken_AreRejectedWith401(string? authorization)
    {
        await using McpServerHost host = await StartHostAsync();

        using HttpResponseMessage response = await PostToolsListAsync(host.EndpointUrl, authorization);

        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
        Assert.Equal("Bearer", Assert.Single(response.Headers.WwwAuthenticate).Scheme);
        string body = await response.Content.ReadAsStringAsync();
        Assert.DoesNotContain(TestToken, body);
    }

    /// <summary>Verifies the token is read per request, so a regenerated token locks out the old one at once.</summary>
    [Fact]
    public async Task RegeneratedToken_AppliesToNextRequest()
    {
        string currentToken = "first-token";
        await using McpServerHost host = await StartHostAsync(tokenProvider: () => currentToken);
        await using (McpClient before = await ConnectAsync(host.EndpointUrl, "first-token"))
        {
            Assert.NotEqual(true, (await before.CallToolAsync("get_app_state")).IsError);
        }

        currentToken = "second-token";

        using HttpResponseMessage oldToken = await PostToolsListAsync(host.EndpointUrl, "Bearer first-token");
        Assert.Equal(HttpStatusCode.Unauthorized, oldToken.StatusCode);
        await using McpClient after = await ConnectAsync(host.EndpointUrl, "second-token");
        Assert.NotEqual(true, (await after.CallToolAsync("get_app_state")).IsError);
    }

    /// <summary>Verifies a host whose token provider returns nothing rejects every request (fails closed).</summary>
    [Fact]
    public async Task MissingServerToken_RejectsEveryRequest()
    {
        await using McpServerHost host = await StartHostAsync(tokenProvider: () => null);

        using HttpResponseMessage response = await PostToolsListAsync(host.EndpointUrl, "Bearer ");

        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
    }

    /// <summary>Verifies the bearer-token rules of <see cref="McpRequestGuard.GetAuthenticationFailure"/>.</summary>
    /// <param name="authorization">Authorization header, or null for none.</param>
    /// <param name="expectedToken">Token the server expects.</param>
    /// <param name="allowed">Expected outcome.</param>
    [Theory]
    [InlineData("Bearer abc123", "abc123", true)]
    [InlineData("bearer abc123", "abc123", true)]
    [InlineData("BEARER  abc123 ", "abc123", true)]
    [InlineData("Bearer abc124", "abc123", false)]
    [InlineData("Bearer abc12", "abc123", false)]
    [InlineData("Bearer ABC123", "abc123", false)]
    [InlineData("Bearer ", "abc123", false)]
    [InlineData("Basic abc123", "abc123", false)]
    [InlineData("abc123", "abc123", false)]
    [InlineData(null, "abc123", false)]
    [InlineData("Bearer abc123", null, false)]
    [InlineData("Bearer ", "", false)]
    public void RequestGuard_RequiresBearerToken(string? authorization, string? expectedToken, bool allowed)
    {
        DefaultHttpContext context = new();
        if (authorization is not null)
        {
            context.Request.Headers.Authorization = authorization;
        }

        string? failure = McpRequestGuard.GetAuthenticationFailure(context.Request, expectedToken);

        Assert.Equal(allowed, failure is null);
    }

    /// <summary>Verifies two Authorization headers are refused even if one carries the right token.</summary>
    [Fact]
    public void RequestGuard_RejectsRepeatedAuthorizationHeaders()
    {
        DefaultHttpContext context = new();
        context.Request.Headers.Authorization = new Microsoft.Extensions.Primitives.StringValues(["Bearer abc123", "Bearer other"]);

        Assert.NotNull(McpRequestGuard.GetAuthenticationFailure(context.Request, "abc123"));
    }

    /// <summary>Verifies a port conflict surfaces as an exception and leaves the host stopped.</summary>
    [Fact]
    public async Task StartAsync_Throws_WhenPortIsInUse()
    {
        TcpListener blocker = new(IPAddress.Loopback, 0);
        blocker.Start();
        try
        {
            int port = ((IPEndPoint)blocker.LocalEndpoint).Port;
            await using McpServerHost host = new(
                new McpServerOptions { Port = port }, CreateSnapshots(), "1", () => TestToken);

            await Assert.ThrowsAnyAsync<IOException>(() => host.StartAsync());
            Assert.False(host.IsRunning);
        }
        finally
        {
            blocker.Stop();
        }
    }

    /// <summary>Verifies stopping releases the port so it can be used again.</summary>
    [Fact]
    public async Task StopAsync_ReleasesPort()
    {
        int port = GetFreePort();
        McpServerHost host = await StartHostAsync(port: port);
        Assert.True(host.IsRunning);

        await host.DisposeAsync();

        Assert.False(host.IsRunning);
        TcpListener listener = new(IPAddress.Loopback, port);
        listener.Start();
        listener.Stop();
    }

    /// <summary>Verifies the Host and Origin rules of <see cref="McpRequestGuard"/>.</summary>
    /// <param name="host">Host header, or null for none.</param>
    /// <param name="origin">Origin header, or null for none.</param>
    /// <param name="allowed">Expected outcome.</param>
    [Theory]
    [InlineData("127.0.0.1:5123", null, true)]
    [InlineData("localhost:5123", null, true)]
    [InlineData("LOCALHOST:5123", null, true)]
    [InlineData("127.0.0.1", null, true)]
    [InlineData("127.0.0.1:5123", "http://localhost:6274", true)]
    [InlineData("127.0.0.1:5123", "http://127.0.0.1:5123", true)]
    [InlineData("127.0.0.1:9999", null, false)]
    [InlineData("evil.example:5123", null, false)]
    [InlineData(null, null, false)]
    [InlineData("127.0.0.1:5123", "https://evil.example", false)]
    [InlineData("127.0.0.1:5123", "http://localhost.evil.example", false)]
    [InlineData("127.0.0.1:5123", "null", false)]
    [InlineData("127.0.0.1:5123", "file://localhost", false)]
    public void RequestGuard_AppliesHostAndOriginRules(string? host, string? origin, bool allowed)
    {
        DefaultHttpContext context = new();
        if (host is not null)
        {
            context.Request.Host = new HostString(host);
        }

        if (origin is not null)
        {
            context.Request.Headers.Origin = origin;
        }

        string? rejection = McpRequestGuard.GetRejectionReason(context.Request, 5123);

        Assert.Equal(allowed, rejection is null);
    }
}
