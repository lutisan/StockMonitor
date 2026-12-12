using Microsoft.AspNetCore.Http;

namespace StockMonitor.Mcp;

/// <summary>
/// Rejects HTTP requests to the MCP endpoint that could come from a web page rather than a local MCP client.
/// </summary>
/// <remarks>
/// The server listens on loopback only, but a page in the user's browser can still send requests to
/// <c>127.0.0.1</c>, or to an attacker-controlled domain that resolves to it (DNS rebinding). Both are blocked:
/// <list type="bullet">
/// <item><c>Host</c> must be <c>127.0.0.1</c> or <c>localhost</c> on the configured port.</item>
/// <item><c>Origin</c>, which browsers add to cross-site requests, must be absent or a loopback origin.
/// <c>Origin: null</c> (sandboxed frames, local files) is rejected.</item>
/// </list>
/// MCP clients such as Claude Code and <c>mcp-remote</c> send no <c>Origin</c>. A bearer token is added in phase 4.
/// </remarks>
internal static class McpRequestGuard
{
    private static readonly string[] LoopbackHosts = ["127.0.0.1", "localhost"];

    /// <summary>Checks a request against the Host and Origin rules.</summary>
    /// <param name="request">The incoming request.</param>
    /// <param name="port">Port the server listens on.</param>
    /// <returns><see langword="null"/> if allowed; otherwise the reason, safe to return to the caller.</returns>
    internal static string? GetRejectionReason(HttpRequest request, int port)
    {
        ArgumentNullException.ThrowIfNull(request);

        HostString host = request.Host;
        if (!host.HasValue || !IsLoopbackHost(host.Host) || (host.Port is int hostPort && hostPort != port))
        {
            return "Host header is not allowed.";
        }

        string? origin = request.Headers.Origin;
        if (string.IsNullOrEmpty(origin))
        {
            return null;
        }

        if (!Uri.TryCreate(origin, UriKind.Absolute, out Uri? originUri) ||
            (originUri.Scheme != Uri.UriSchemeHttp && originUri.Scheme != Uri.UriSchemeHttps) ||
            !IsLoopbackHost(originUri.Host))
        {
            return "Origin is not allowed.";
        }

        return null;
    }

    private static bool IsLoopbackHost(string host) =>
        LoopbackHosts.Contains(host, StringComparer.OrdinalIgnoreCase);
}
