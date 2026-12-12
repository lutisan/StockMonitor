using System.IO;
using StockMonitor.Services;
using StockMonitor.Tests.Helpers;

namespace StockMonitor.Tests;

/// <summary>
/// Unit tests for <see cref="AppPreferencesService"/> verifying initial Documents directory fallback,
/// last-file persistence, and last-directory memory across launches.
/// </summary>
public sealed class AppPreferencesServiceTests
{
    /// <summary>Verifies that the initial directory defaults to the configured Documents folder when no preferences exist.</summary>
    [Fact]
    public void InitialDirectory_DefaultsToConfiguredDocumentsFolder_WhenNoPreferencesExist()
    {
        using TempTestDirectory tempDir = new();
        string prefsPath = tempDir.FilePath("app_preferences.json");
        string fakeDocsDir = tempDir.FilePath("Documents");
        Directory.CreateDirectory(fakeDocsDir);

        AppPreferencesService service = new(prefsPath, fakeDocsDir);

        Assert.Null(service.GetLastFilePath());
        Assert.Equal(fakeDocsDir, service.GetInitialDirectory());
    }

    /// <summary>Verifies that <see cref="AppPreferencesService.RecordFileAccess"/> persists the last file path and folder across restarts.</summary>
    [Fact]
    public void RecordFileAccess_PersistsLastFilePathAndDirectoryAcrossInstances()
    {
        using TempTestDirectory tempDir = new();
        string prefsPath = tempDir.FilePath("app_preferences.json");
        string fakeDocsDir = tempDir.FilePath("Documents");
        string customDir = tempDir.FilePath("MyPortfolios");
        Directory.CreateDirectory(fakeDocsDir);
        Directory.CreateDirectory(customDir);

        string portfolioPath = Path.Combine(customDir, "retirement.json");

        AppPreferencesService writer = new(prefsPath, fakeDocsDir);
        writer.RecordFileAccess(portfolioPath);

        // Reload in a brand-new instance simulating application restart
        AppPreferencesService reader = new(prefsPath, fakeDocsDir);
        Assert.Equal(portfolioPath, reader.GetLastFilePath());
        Assert.Equal(customDir, reader.GetInitialDirectory());
    }

    /// <summary>Verifies that <see cref="AppPreferencesService.GetInitialDirectory"/> falls back to Documents if the recorded folder was deleted.</summary>
    [Fact]
    public void GetInitialDirectory_FallsBackToDocuments_WhenRecordedDirectoryWasDeleted()
    {
        using TempTestDirectory tempDir = new();
        string prefsPath = tempDir.FilePath("app_preferences.json");
        string fakeDocsDir = tempDir.FilePath("Documents");
        string deletedDir = tempDir.FilePath("TemporaryFolder");
        Directory.CreateDirectory(fakeDocsDir);
        Directory.CreateDirectory(deletedDir);

        AppPreferencesService writer = new(prefsPath, fakeDocsDir);
        writer.RecordFileAccess(Path.Combine(deletedDir, "old.json"));
        Directory.Delete(deletedDir, recursive: true);

        AppPreferencesService reader = new(prefsPath, fakeDocsDir);
        Assert.Equal(fakeDocsDir, reader.GetInitialDirectory());
    }

    /// <summary>Verifies the MCP server is off and no token exists until the user turns it on.</summary>
    [Fact]
    public void McpAccess_IsOffByDefault_WithoutToken()
    {
        using TempTestDirectory tempDir = new();

        AppPreferencesService service = new(tempDir.FilePath("app_preferences.json"), tempDir.Path);

        Assert.False(service.IsMcpEnabled());
        Assert.Null(service.GetMcpToken());
    }

    /// <summary>Verifies preferences saved before the MCP server setting existed load with the server off.</summary>
    [Fact]
    public void McpAccess_IsOff_ForPreferencesFromEarlierVersions()
    {
        using TempTestDirectory tempDir = new();
        string prefsPath = tempDir.FilePath("app_preferences.json");
        File.WriteAllText(prefsPath, """{ "LastFilePath": "C:\\data\\portfolio.json" }""");

        AppPreferencesService service = new(prefsPath, tempDir.Path);

        Assert.False(service.IsMcpEnabled());
        Assert.Null(service.GetMcpToken());
        Assert.Equal(@"C:\data\portfolio.json", service.GetLastFilePath());
    }

    /// <summary>Verifies the on/off choice and the token persist, and the token is 32 random bytes in Base64Url.</summary>
    [Fact]
    public void McpEnabledAndToken_PersistAcrossInstances()
    {
        using TempTestDirectory tempDir = new();
        string prefsPath = tempDir.FilePath("app_preferences.json");

        AppPreferencesService writer = new(prefsPath, tempDir.Path);
        string token = writer.GetOrCreateMcpToken();
        writer.SetMcpEnabled(true);

        Assert.Equal(token, writer.GetOrCreateMcpToken());
        Assert.Matches("^[A-Za-z0-9_-]{43}$", token);
        AppPreferencesService reader = new(prefsPath, tempDir.Path);
        Assert.True(reader.IsMcpEnabled());
        Assert.Equal(token, reader.GetMcpToken());

        reader.SetMcpEnabled(false);
        Assert.False(new AppPreferencesService(prefsPath, tempDir.Path).IsMcpEnabled());
    }

    /// <summary>Verifies a regenerated token replaces the old one on disk and differs from it.</summary>
    [Fact]
    public void RegenerateMcpToken_ReplacesPersistedToken()
    {
        using TempTestDirectory tempDir = new();
        string prefsPath = tempDir.FilePath("app_preferences.json");
        AppPreferencesService service = new(prefsPath, tempDir.Path);
        string original = service.GetOrCreateMcpToken();

        string regenerated = service.RegenerateMcpToken();

        Assert.NotEqual(original, regenerated);
        Assert.Equal(regenerated, service.GetMcpToken());
        Assert.Equal(regenerated, new AppPreferencesService(prefsPath, tempDir.Path).GetMcpToken());
    }
}
