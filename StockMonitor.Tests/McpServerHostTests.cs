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
    private static int GetFreePort()
    {
        TcpListener listener = new(IPAddress.Loopback, 0);
        listener.Start();
        int port = ((IPEndPoint)listener.LocalEndpoint).Port;
        listener.Stop();
        return port;
    }

    private static async Task<McpServerHost> StartHostAsync(FakePortfolioReadSource? source = null, int? port = null)
    {
        PortfolioSnapshotService snapshots = new(
            source ?? new FakePortfolioReadSource(), TimeProvider.System, "9.9.9", TimeSpan.FromMilliseconds(200));
        McpServerHost host = new(new McpServerOptions { Port = port ?? GetFreePort() }, snapshots, "9.9.9");
        await host.StartAsync();
        return host;
    }

    private static Task<McpClient> ConnectAsync(McpServerHost host) =>
        McpClient.CreateAsync(new HttpClientTransport(new HttpClientTransportOptions
        {
            Endpoint = new Uri(host.EndpointUrl),
            TransportMode = HttpTransportMode.StreamableHttp
        }));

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

    /// <summary>Verifies a busy app is reported to Claude as a tool error, not a protocol failure.</summary>
    [Fact]
    public async Task CallGetAppState_ReturnsToolError_WhenAppIsBusy()
    {
        await using McpServerHost host = await StartHostAsync(new FakePortfolioReadSource { IsBusy = true });
        await using McpClient client = await ConnectAsync(host);

        CallToolResult result = await client.CallToolAsync("get_app_state");

        Assert.True(result.IsError);
        string message = Assert.IsType<TextContentBlock>(Assert.Single(result.Content)).Text;
        Assert.Contains("busy", message, StringComparison.OrdinalIgnoreCase);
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

    /// <summary>Verifies a port conflict surfaces as an exception and leaves the host stopped.</summary>
    [Fact]
    public async Task StartAsync_Throws_WhenPortIsInUse()
    {
        TcpListener blocker = new(IPAddress.Loopback, 0);
        blocker.Start();
        try
        {
            int port = ((IPEndPoint)blocker.LocalEndpoint).Port;
            PortfolioSnapshotService snapshots = new(new FakePortfolioReadSource(), TimeProvider.System, "1");
            await using McpServerHost host = new(new McpServerOptions { Port = port }, snapshots, "1");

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
