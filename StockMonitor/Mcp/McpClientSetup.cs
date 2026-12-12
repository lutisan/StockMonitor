using System.Text.Json;
using System.Text.Json.Nodes;

namespace StockMonitor.Mcp;

/// <summary>
/// How one kind of MCP client connects to StockMonitor's server: the text the user copies (a command to run or a
/// configuration entry to paste) with the server URL and access token filled in.
/// </summary>
/// <param name="Id">
/// Stable identifier; also the suffix of the client's resource keys: <c>Tip_McpSetup_{Id}</c> (where to run or paste
/// the text) and, when <paramref name="ProductName"/> is <see langword="null"/>, <c>Menu_McpSetup_{Id}</c>.
/// </param>
/// <param name="ProductName">Product name shown in the menu, not translated; <see langword="null"/> for a localized name.</param>
/// <param name="Build">Builds the text from the endpoint URL and the access token.</param>
internal sealed record McpClientSetup(string Id, string? ProductName, Func<string, string, string> Build)
{
    /// <summary>Name the server is registered under in every client.</summary>
    internal const string ServerName = "stockmonitor";

    private static readonly JsonSerializerOptions IndentedJson = new() { WriteIndented = true };

    /// <summary>
    /// Gets the supported clients, in menu order. Only clients that run on the user's computer can reach a server on
    /// <c>127.0.0.1</c>: ChatGPT and Claude's own remote connectors connect from the provider's cloud, so they are
    /// not listed; Claude Desktop is reached through the <c>mcp-remote</c> bridge instead.
    /// </summary>
    internal static IReadOnlyList<McpClientSetup> All { get; } =
    [
        new("ClaudeCode", "Claude Code", ClaudeCodeCommand),
        new("ClaudeDesktop", "Claude Desktop", ClaudeDesktopConfig),
        new("Antigravity", "Google Antigravity", AntigravityCommand),
        new("GeminiCli", "Gemini CLI", GeminiCliCommand),
        new("Codex", "OpenAI Codex", CodexConfig),
        new("GitHubCopilot", "GitHub Copilot", GitHubCopilotConfig),
        new("Other", null, GenericSettings)
    ];

    /// <summary>Claude Code: registers the server for the current user, so it is available in every project.</summary>
    /// <param name="url">Endpoint URL.</param>
    /// <param name="token">Access token.</param>
    /// <returns>The command line.</returns>
    internal static string ClaudeCodeCommand(string url, string token) =>
        $"claude mcp add --transport http --scope user {ServerName} {url} --header \"Authorization: Bearer {token}\"";

    /// <summary>
    /// Claude Desktop: an <c>mcpServers</c> entry for <c>claude_desktop_config.json</c>. Claude Desktop starts local
    /// servers as processes, so the <c>mcp-remote</c> bridge (Node.js) connects to the HTTP endpoint. The header is
    /// passed as <c>Authorization:${AUTH_HEADER}</c> because Claude Desktop on Windows does not escape spaces in
    /// <c>args</c>; the space-containing value lives in <c>env</c>, as the mcp-remote README recommends.
    /// </summary>
    /// <param name="url">Endpoint URL.</param>
    /// <param name="token">Access token.</param>
    /// <returns>Indented JSON.</returns>
    internal static string ClaudeDesktopConfig(string url, string token) =>
        McpServersJson(new JsonObject
        {
            ["command"] = "npx",
            ["args"] = new JsonArray("-y", "mcp-remote", url, "--header", "Authorization:${AUTH_HEADER}"),
            ["env"] = new JsonObject { ["AUTH_HEADER"] = $"Bearer {token}" }
        });

    /// <summary>Google Antigravity: <c>agy mcp add</c> writes the global <c>mcp_config.json</c> the IDE also reads.</summary>
    /// <param name="url">Endpoint URL.</param>
    /// <param name="token">Access token.</param>
    /// <returns>The command line.</returns>
    internal static string AntigravityCommand(string url, string token) =>
        $"agy mcp add --type http -H \"Authorization: Bearer {token}\" {ServerName} {url}";

    /// <summary>Gemini CLI: registers the server in the user settings, so it is available in every project.</summary>
    /// <param name="url">Endpoint URL.</param>
    /// <param name="token">Access token.</param>
    /// <returns>The command line.</returns>
    internal static string GeminiCliCommand(string url, string token) =>
        $"gemini mcp add --transport http --scope user --header \"Authorization: Bearer {token}\" {ServerName} {url}";

    /// <summary>OpenAI Codex: a <c>[mcp_servers.stockmonitor]</c> table for <c>~/.codex/config.toml</c>.</summary>
    /// <param name="url">Endpoint URL.</param>
    /// <param name="token">Access token.</param>
    /// <returns>TOML.</returns>
    internal static string CodexConfig(string url, string token) =>
        string.Join(
            Environment.NewLine,
            $"[mcp_servers.{ServerName}]",
            $"url = \"{url}\"",
            $"http_headers = {{ Authorization = \"Bearer {token}\" }}");

    /// <summary>GitHub Copilot: an <c>mcpServers</c> entry for <c>~/.copilot/mcp-config.json</c>.</summary>
    /// <param name="url">Endpoint URL.</param>
    /// <param name="token">Access token.</param>
    /// <returns>Indented JSON.</returns>
    internal static string GitHubCopilotConfig(string url, string token) =>
        McpServersJson(new JsonObject
        {
            ["type"] = "http",
            ["url"] = url,
            ["headers"] = new JsonObject { ["Authorization"] = $"Bearer {token}" },
            ["tools"] = new JsonArray("*")
        });

    /// <summary>Any other client: the values to enter in its settings.</summary>
    /// <param name="url">Endpoint URL.</param>
    /// <param name="token">Access token.</param>
    /// <returns>Plain text, one value per line.</returns>
    internal static string GenericSettings(string url, string token) =>
        string.Join(
            Environment.NewLine,
            $"Name: {ServerName}",
            $"URL: {url}",
            "Transport: Streamable HTTP",
            $"Header: Authorization: Bearer {token}");

    private static string McpServersJson(JsonObject server) =>
        new JsonObject { ["mcpServers"] = new JsonObject { [ServerName] = server } }.ToJsonString(IndentedJson);
}
