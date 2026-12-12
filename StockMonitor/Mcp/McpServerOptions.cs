using Microsoft.Extensions.Configuration;

namespace StockMonitor.Mcp;

/// <summary>
/// Settings for the embedded MCP server that gives AI assistants read access to the opened portfolio,
/// bound from the <c>Mcp</c> section of <c>appconfig.json</c>.
/// </summary>
public sealed class McpServerOptions
{
    /// <summary>Name of the configuration section in <c>appconfig.json</c>.</summary>
    public const string SectionName = "Mcp";

    /// <summary>Port used when the configuration does not provide a valid one.</summary>
    public const int DefaultPort = 5123;

    /// <summary>
    /// Loopback address the server binds to. Intentionally not configurable,
    /// so the server is never reachable from other machines.
    /// </summary>
    public const string BindAddress = "127.0.0.1";

    /// <summary>Path of the MCP endpoint on the local server.</summary>
    public const string EndpointPath = "/mcp";

    /// <summary>Gets the TCP port the server listens on (1–65535).</summary>
    public int Port { get; init; } = DefaultPort;

    /// <summary>
    /// Gets a description of why the configured values were rejected and defaults were used,
    /// or <see langword="null"/> when the configuration was valid.
    /// </summary>
    public string? ConfigurationWarning { get; init; }

    /// <summary>Gets the URL MCP clients connect to, for example <c>http://127.0.0.1:5123/mcp</c>.</summary>
    public string EndpointUrl => $"http://{BindAddress}:{Port}{EndpointPath}";

    /// <summary>
    /// Reads the <see cref="SectionName"/> section. Invalid values never throw: they fall back to
    /// <see cref="DefaultPort"/> and are reported through <see cref="ConfigurationWarning"/>.
    /// </summary>
    /// <param name="configuration">Application configuration.</param>
    /// <returns>The validated options.</returns>
    public static McpServerOptions FromConfiguration(IConfiguration configuration)
    {
        ArgumentNullException.ThrowIfNull(configuration);

        string? rawPort = configuration.GetSection(SectionName)[nameof(Port)];
        if (string.IsNullOrWhiteSpace(rawPort))
        {
            return new McpServerOptions();
        }

        if (!int.TryParse(rawPort.Trim(), System.Globalization.NumberStyles.Integer,
                System.Globalization.CultureInfo.InvariantCulture, out int port))
        {
            return new McpServerOptions
            {
                ConfigurationWarning = $"{SectionName}:{nameof(Port)} value '{rawPort}' is not a number; using {DefaultPort}."
            };
        }

        if (port is < 1 or > 65535)
        {
            return new McpServerOptions
            {
                ConfigurationWarning = $"{SectionName}:{nameof(Port)} value {port} is outside 1-65535; using {DefaultPort}."
            };
        }

        return new McpServerOptions { Port = port };
    }
}
