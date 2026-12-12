using Microsoft.Extensions.Configuration;

namespace StockMonitor.Services;

/// <summary>
/// Builds the read-only application configuration from <c>appconfig.json</c> next to the executable,
/// overridable by environment variables prefixed with <c>STOCKMONITOR_</c>
/// (for example <c>STOCKMONITOR_Mcp__Port=6000</c>).
/// </summary>
public static class AppConfiguration
{
    /// <summary>File name of the application configuration file copied to the output directory.</summary>
    public const string FileName = "appconfig.json";

    /// <summary>Prefix of environment variables that override values from <see cref="FileName"/>.</summary>
    public const string EnvironmentVariablePrefix = "STOCKMONITOR_";

    /// <summary>
    /// Builds the configuration. A missing <see cref="FileName"/> is allowed, so built-in defaults apply.
    /// </summary>
    /// <param name="baseDirectory">Folder containing <see cref="FileName"/>; defaults to the application folder.</param>
    /// <param name="includeEnvironmentVariables">Whether <see cref="EnvironmentVariablePrefix"/> variables override file values.</param>
    /// <returns>The built configuration root.</returns>
    public static IConfigurationRoot Build(string? baseDirectory = null, bool includeEnvironmentVariables = true)
    {
        ConfigurationBuilder builder = new();
        builder
            .SetBasePath(baseDirectory ?? AppContext.BaseDirectory)
            .AddJsonFile(FileName, optional: true, reloadOnChange: false);

        if (includeEnvironmentVariables)
        {
            builder.AddEnvironmentVariables(EnvironmentVariablePrefix);
        }

        return builder.Build();
    }
}
