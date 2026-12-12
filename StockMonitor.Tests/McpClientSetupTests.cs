using System.Text.Json;
using StockMonitor.Mcp;
using StockMonitor.Services;

namespace StockMonitor.Tests;

/// <summary>
/// Pins the exact text <see cref="McpClientSetup"/> produces for each MCP client, so a change to a client's syntax is
/// deliberate. The formats follow each client's documentation as of December 2026.
/// </summary>
public sealed class McpClientSetupTests
{
    private const string Url = "http://127.0.0.1:5123/mcp";
    private const string Token = "AbC-123_xyz";

    /// <summary>Verifies the Claude Code command registers the server for the user with the bearer header.</summary>
    [Fact]
    public void ClaudeCode_IsUserScopedAddCommand()
    {
        Assert.Equal(
            "claude mcp add --transport http --scope user stockmonitor http://127.0.0.1:5123/mcp " +
            "--header \"Authorization: Bearer AbC-123_xyz\"",
            McpClientSetup.ClaudeCodeCommand(Url, Token));
    }

    /// <summary>Verifies the Gemini CLI command uses the HTTP transport, user scope, and the bearer header.</summary>
    [Fact]
    public void GeminiCli_IsUserScopedAddCommand()
    {
        Assert.Equal(
            "gemini mcp add --transport http --scope user --header \"Authorization: Bearer AbC-123_xyz\" " +
            "stockmonitor http://127.0.0.1:5123/mcp",
            McpClientSetup.GeminiCliCommand(Url, Token));
    }

    /// <summary>Verifies the Antigravity command uses <c>agy mcp add</c> with the HTTP type and the bearer header.</summary>
    [Fact]
    public void Antigravity_IsAgyAddCommand()
    {
        Assert.Equal(
            "agy mcp add --type http -H \"Authorization: Bearer AbC-123_xyz\" stockmonitor http://127.0.0.1:5123/mcp",
            McpClientSetup.AntigravityCommand(Url, Token));
    }

    /// <summary>Verifies the Codex entry is a <c>[mcp_servers.stockmonitor]</c> TOML table with a static header.</summary>
    [Fact]
    public void Codex_IsTomlTableWithHttpHeaders()
    {
        Assert.Equal(
            new[]
            {
                "[mcp_servers.stockmonitor]",
                "url = \"http://127.0.0.1:5123/mcp\"",
                "http_headers = { Authorization = \"Bearer AbC-123_xyz\" }"
            },
            McpClientSetup.CodexConfig(Url, Token).Split(Environment.NewLine));
    }

    /// <summary>
    /// Verifies the Claude Desktop entry starts the mcp-remote bridge and keeps the space-containing header value in
    /// <c>env</c>, because Claude Desktop on Windows does not escape spaces in <c>args</c>.
    /// </summary>
    [Fact]
    public void ClaudeDesktop_UsesMcpRemoteBridgeWithHeaderInEnv()
    {
        using JsonDocument doc = JsonDocument.Parse(McpClientSetup.ClaudeDesktopConfig(Url, Token));
        JsonElement server = doc.RootElement.GetProperty("mcpServers").GetProperty("stockmonitor");

        Assert.Equal("npx", server.GetProperty("command").GetString());
        Assert.Equal(
            new[] { "-y", "mcp-remote", Url, "--header", "Authorization:${AUTH_HEADER}" },
            server.GetProperty("args").EnumerateArray().Select(a => a.GetString()));
        Assert.All(server.GetProperty("args").EnumerateArray(), a => Assert.DoesNotContain(" ", a.GetString()));
        Assert.Equal("Bearer AbC-123_xyz", server.GetProperty("env").GetProperty("AUTH_HEADER").GetString());
    }

    /// <summary>Verifies the GitHub Copilot entry is an HTTP server with the bearer header and all tools enabled.</summary>
    [Fact]
    public void GitHubCopilot_IsHttpServerWithHeaders()
    {
        using JsonDocument doc = JsonDocument.Parse(McpClientSetup.GitHubCopilotConfig(Url, Token));
        JsonElement server = doc.RootElement.GetProperty("mcpServers").GetProperty("stockmonitor");

        Assert.Equal("http", server.GetProperty("type").GetString());
        Assert.Equal(Url, server.GetProperty("url").GetString());
        Assert.Equal("Bearer AbC-123_xyz", server.GetProperty("headers").GetProperty("Authorization").GetString());
        Assert.Equal("*", Assert.Single(server.GetProperty("tools").EnumerateArray()).GetString());
    }

    /// <summary>Verifies the generic entry lists the URL, transport, and header a client needs.</summary>
    [Fact]
    public void Other_ListsUrlTransportAndHeader()
    {
        string text = McpClientSetup.GenericSettings(Url, Token);

        Assert.Contains("URL: http://127.0.0.1:5123/mcp", text);
        Assert.Contains("Streamable HTTP", text);
        Assert.Contains("Header: Authorization: Bearer AbC-123_xyz", text);
    }

    /// <summary>
    /// Verifies every client has a unique id, a menu name, and paste instructions in both languages, so adding a
    /// client without its strings fails here.
    /// </summary>
    [Fact]
    public void EveryClient_HasUniqueIdNameAndInstructions()
    {
        System.Resources.ResourceManager resources =
            new("StockMonitor.Resources.Strings", typeof(LocalizationService).Assembly);

        Assert.Equal(McpClientSetup.All.Count, McpClientSetup.All.Select(s => s.Id).Distinct().Count());
        foreach (McpClientSetup setup in McpClientSetup.All)
        {
            foreach (string culture in new[] { "en", "sk" })
            {
                System.Globalization.CultureInfo info = System.Globalization.CultureInfo.GetCultureInfo(culture);
                Assert.False(string.IsNullOrWhiteSpace(resources.GetString($"Tip_McpSetup_{setup.Id}", info)), setup.Id);
                Assert.True(
                    setup.ProductName is not null ||
                    !string.IsNullOrWhiteSpace(resources.GetString($"Menu_McpSetup_{setup.Id}", info)),
                    setup.Id);
            }
        }
    }
}
