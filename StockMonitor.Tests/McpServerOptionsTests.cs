using System.IO;
using Microsoft.Extensions.Configuration;
using StockMonitor.Mcp;
using StockMonitor.Services;
using StockMonitor.Tests.Helpers;

namespace StockMonitor.Tests;

/// <summary>
/// Unit tests for <see cref="McpServerOptions"/> and <see cref="AppConfiguration"/> verifying that the MCP port
/// is read from <c>appconfig.json</c> and that invalid values fall back to the default without throwing.
/// </summary>
public sealed class McpServerOptionsTests
{
    /// <summary>Verifies that the port configured in <c>appconfig.json</c> is used.</summary>
    [Fact]
    public void FromConfiguration_ReadsPortFromAppConfigJson()
    {
        using TempTestDirectory tempDir = new();
        File.WriteAllText(tempDir.FilePath(AppConfiguration.FileName), """{ "Mcp": { "Port": 6001 } }""");

        McpServerOptions options = McpServerOptions.FromConfiguration(
            AppConfiguration.Build(tempDir.Path, includeEnvironmentVariables: false));

        Assert.Equal(6001, options.Port);
        Assert.Null(options.ConfigurationWarning);
        Assert.Equal("http://127.0.0.1:6001/mcp", options.EndpointUrl);
    }

    /// <summary>Verifies that the default port is used when <c>appconfig.json</c> is missing.</summary>
    [Fact]
    public void FromConfiguration_UsesDefaultPort_WhenFileIsMissing()
    {
        using TempTestDirectory tempDir = new();

        McpServerOptions options = McpServerOptions.FromConfiguration(
            AppConfiguration.Build(tempDir.Path, includeEnvironmentVariables: false));

        Assert.Equal(McpServerOptions.DefaultPort, options.Port);
        Assert.Null(options.ConfigurationWarning);
    }

    /// <summary>Verifies that invalid port values fall back to the default and report a warning.</summary>
    /// <param name="rawPort">Configured port value.</param>
    [Theory]
    [InlineData("abc")]
    [InlineData("0")]
    [InlineData("65536")]
    [InlineData("-5")]
    public void FromConfiguration_FallsBackToDefault_WhenPortIsInvalid(string rawPort)
    {
        IConfiguration configuration = new ConfigurationBuilder()
            .AddInMemoryCollection(new Dictionary<string, string?> { ["Mcp:Port"] = rawPort })
            .Build();

        McpServerOptions options = McpServerOptions.FromConfiguration(configuration);

        Assert.Equal(McpServerOptions.DefaultPort, options.Port);
        Assert.NotNull(options.ConfigurationWarning);
    }

    /// <summary>Verifies that the shipped <c>appconfig.json</c> is copied to the output folder and sets port 5123.</summary>
    [Fact]
    public void ShippedAppConfig_SetsDefaultPort()
    {
        string shippedPath = Path.Combine(AppContext.BaseDirectory, AppConfiguration.FileName);
        Assert.True(File.Exists(shippedPath), $"Expected {shippedPath} to be copied to the output folder.");

        McpServerOptions options = McpServerOptions.FromConfiguration(
            AppConfiguration.Build(AppContext.BaseDirectory, includeEnvironmentVariables: false));

        Assert.Equal(5123, options.Port);
    }
}
