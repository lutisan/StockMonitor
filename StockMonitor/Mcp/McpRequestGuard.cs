using System.Security.Cryptography;
using System.Text;
using Microsoft.AspNetCore.Http;

namespace StockMonitor.Mcp;

/// <summary>
/// Rejects HTTP requests to the MCP endpoint that could come from a web page or from a local program the user has not
/// given the access token.
/// </summary>
/// <remarks>
/// The server listens on loopback only, but a page in the user's browser can still send requests to
/// <c>127.0.0.1</c>, or to an attacker-controlled domain that resolves to it (DNS rebinding). Both are blocked by
/// <see cref="GetRejectionReason"/> (403):
/// <list type="bullet">
/// <item><c>Host</c> must be <c>127.0.0.1</c> or <c>localhost</c> on the configured port.</item>
/// <item><c>Origin</c>, which browsers add to cross-site requests, must be absent or a loopback origin.
/// <c>Origin: null</c> (sandboxed frames, local files) is rejected.</item>
/// </list>
/// MCP clients such as Claude Code and <c>mcp-remote</c> send no <c>Origin</c>. Any other program on the computer can
/// reach the port too, so every request must also carry <c>Authorization: Bearer &lt;token&gt;</c>, checked by
/// <see cref="GetAuthenticationFailure"/> (401).
/// </remarks>
internal static class McpRequestGuard
{
    /// <summary>Value of the <c>WWW-Authenticate</c> header sent with a 401 response.</summary>
    internal const string BearerChallenge = "Bearer";

    private const string BearerPrefix = "Bearer ";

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

    /// <summary>
    /// Checks that the request carries exactly one <c>Authorization: Bearer &lt;token&gt;</c> header with the expected
    /// token. The comparison takes the same time wherever the tokens differ, so timing does not reveal the token.
    /// </summary>
    /// <param name="request">The incoming request.</param>
    /// <param name="expectedToken">The current access token; if empty, every request is rejected.</param>
    /// <returns><see langword="null"/> if authenticated; otherwise the reason, safe to return to the caller.</returns>
    internal static string? GetAuthenticationFailure(HttpRequest request, string? expectedToken)
    {
        ArgumentNullException.ThrowIfNull(request);

        if (string.IsNullOrEmpty(expectedToken))
        {
            return "The MCP server has no access token. Turn it off and on again in StockMonitor (File > MCP server).";
        }

        if (request.Headers.Authorization.Count != 1 ||
            request.Headers.Authorization[0] is not { } authorization ||
            !authorization.StartsWith(BearerPrefix, StringComparison.OrdinalIgnoreCase))
        {
            return "An 'Authorization: Bearer <token>' header is required. In StockMonitor, use File > MCP server > Copy client setup.";
        }

        byte[] presented = Encoding.UTF8.GetBytes(authorization.AsSpan(BearerPrefix.Length).Trim().ToString());
        byte[] expected = Encoding.UTF8.GetBytes(expectedToken);
        return CryptographicOperations.FixedTimeEquals(presented, expected)
            ? null
            : "The access token is not valid. It may have been regenerated: in StockMonitor, use File > MCP server > Copy client setup again.";
    }

    private static bool IsLoopbackHost(string host) =>
        LoopbackHosts.Contains(host, StringComparer.OrdinalIgnoreCase);
}
