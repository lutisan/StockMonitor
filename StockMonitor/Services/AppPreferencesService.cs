using System.Buffers.Text;
using System.IO;
using System.Security.Cryptography;
using System.Text.Json;

namespace StockMonitor.Services;

/// <summary>
/// Persists lightweight user shell preferences (last opened/saved document path and directory, MCP server switch and access token).
/// Passwords are never stored here.
/// </summary>
public sealed class AppPreferences
{
    /// <summary>Gets or sets the full path of the most recently opened or saved portfolio JSON file.</summary>
    public string? LastFilePath { get; set; }

    /// <summary>Gets or sets the most recently used folder for opening or saving portfolio JSON files.</summary>
    public string? LastDirectory { get; set; }

    /// <summary>Gets or sets a value indicating whether the MCP server for AI assistants starts with the app. Off by default.</summary>
    public bool McpEnabled { get; set; }

    /// <summary>
    /// Gets or sets the bearer token MCP clients must send. Created when access is first turned on; it is a credential,
    /// so it is never logged or shown in the UI, only copied into a client setup on request.
    /// </summary>
    public string? McpToken { get; set; }
}

/// <summary>
/// Reads and writes <see cref="AppPreferences"/> in the local StockMonitor data directory.
/// </summary>
/// <remarks>
/// Storage location (resolved via <see cref="PortfolioStorageService.ResolveDefaultDataDirectory"/>):
/// <list type="bullet">
///   <item>
///     <description>Default disk path: <c>%LocalAppData%\StockMonitor\app_preferences.json</c></description>
///   </item>
///   <item>
///     <description>Override: if the <c>STOCKMONITOR_DATA_DIR</c> environment variable is set, stored at <c>%STOCKMONITOR_DATA_DIR%\app_preferences.json</c>.</description>
///   </item>
/// </list>
/// </remarks>
public sealed class AppPreferencesService
{
    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        WriteIndented = true
    };

    private readonly string _preferencesFilePath;
    private readonly string _defaultInitialDirectory;
    private readonly object _lock = new();
    private AppPreferences _current;

    /// <summary>
    /// Initializes a new instance of <see cref="AppPreferencesService"/> using the default app data folder
    /// and the user's Documents folder as the initial file dialog directory.
    /// </summary>
    public AppPreferencesService()
        : this(
            Path.Combine(PortfolioStorageService.ResolveDefaultDataDirectory(), "app_preferences.json"),
            ResolveDefaultDocumentsDirectory())
    {
    }

    internal AppPreferencesService(string preferencesFilePath, string defaultInitialDirectory)
    {
        _preferencesFilePath = preferencesFilePath;
        _defaultInitialDirectory = defaultInitialDirectory;
        _current = LoadInternal();
    }

    /// <summary>
    /// Resolves the initial default directory (<c>&lt;user&gt;\Documents</c>).
    /// </summary>
    public static string ResolveDefaultDocumentsDirectory()
    {
        string docs = Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments);
        if (!string.IsNullOrWhiteSpace(docs))
        {
            return docs;
        }

        return Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
    }

    /// <summary>
    /// Gets the last opened or saved file path, or <see langword="null"/> if none has been recorded.
    /// </summary>
    public string? GetLastFilePath()
    {
        lock (_lock)
        {
            return string.IsNullOrWhiteSpace(_current.LastFilePath) ? null : _current.LastFilePath;
        }
    }

    /// <summary>
    /// Gets the predefined directory for Open/Save dialogs: the last used directory if it exists,
    /// otherwise the user's Documents folder.
    /// </summary>
    public string GetInitialDirectory()
    {
        lock (_lock)
        {
            if (!string.IsNullOrWhiteSpace(_current.LastDirectory) && Directory.Exists(_current.LastDirectory))
            {
                return _current.LastDirectory;
            }

            if (!string.IsNullOrWhiteSpace(_current.LastFilePath))
            {
                string? fileDir = Path.GetDirectoryName(_current.LastFilePath);
                if (!string.IsNullOrWhiteSpace(fileDir) && Directory.Exists(fileDir))
                {
                    return fileDir;
                }
            }

            return _defaultInitialDirectory;
        }
    }

    /// <summary>
    /// Records the last opened or saved file path and its containing directory to persistent preferences.
    /// </summary>
    public void RecordFileAccess(string filePath)
    {
        if (string.IsNullOrWhiteSpace(filePath))
        {
            return;
        }

        string fullPath = Path.GetFullPath(filePath);
        string? directory = Path.GetDirectoryName(fullPath);

        lock (_lock)
        {
            _current.LastFilePath = fullPath;
            if (!string.IsNullOrWhiteSpace(directory))
            {
                _current.LastDirectory = directory;
            }

            SaveInternal(_current);
        }
    }

    /// <summary>Gets a value indicating whether the MCP server is turned on. Off until the user turns it on.</summary>
    /// <returns><see langword="true"/> if the MCP server should run.</returns>
    public bool IsMcpEnabled()
    {
        lock (_lock)
        {
            return _current.McpEnabled;
        }
    }

    /// <summary>Turns the MCP server on or off and persists the choice.</summary>
    /// <param name="enabled">Whether the MCP server should run.</param>
    public void SetMcpEnabled(bool enabled)
    {
        lock (_lock)
        {
            if (_current.McpEnabled == enabled)
            {
                return;
            }

            _current.McpEnabled = enabled;
            SaveInternal(_current);
        }
    }

    /// <summary>Gets the MCP access token, or <see langword="null"/> if none has been created yet.</summary>
    /// <returns>The token.</returns>
    public string? GetMcpToken()
    {
        lock (_lock)
        {
            return string.IsNullOrWhiteSpace(_current.McpToken) ? null : _current.McpToken;
        }
    }

    /// <summary>Returns the MCP access token, creating and persisting one first if none exists.</summary>
    /// <returns>The token.</returns>
    public string GetOrCreateMcpToken()
    {
        lock (_lock)
        {
            if (!string.IsNullOrWhiteSpace(_current.McpToken))
            {
                return _current.McpToken;
            }

            _current.McpToken = CreateToken();
            SaveInternal(_current);
            return _current.McpToken;
        }
    }

    /// <summary>Replaces the MCP access token with a new one; clients using the old token lose access.</summary>
    /// <returns>The new token.</returns>
    public string RegenerateMcpToken()
    {
        lock (_lock)
        {
            _current.McpToken = CreateToken();
            SaveInternal(_current);
            return _current.McpToken;
        }
    }

    /// <summary>Creates a token from 32 cryptographically random bytes, Base64Url-encoded (43 characters, no padding).</summary>
    private static string CreateToken() => Base64Url.EncodeToString(RandomNumberGenerator.GetBytes(32));

    private AppPreferences LoadInternal()
    {
        try
        {
            if (File.Exists(_preferencesFilePath))
            {
                string json = File.ReadAllText(_preferencesFilePath);
                AppPreferences? loaded = JsonSerializer.Deserialize<AppPreferences>(json, JsonOptions);
                if (loaded != null)
                {
                    return loaded;
                }
            }
        }
        catch
        {
            // Ignore corrupted preferences and use defaults
        }

        return new AppPreferences();
    }

    private void SaveInternal(AppPreferences preferences)
    {
        try
        {
            string? dir = Path.GetDirectoryName(_preferencesFilePath);
            if (!string.IsNullOrWhiteSpace(dir))
            {
                Directory.CreateDirectory(dir);
            }

            string tempPath = _preferencesFilePath + ".tmp";
            string json = JsonSerializer.Serialize(preferences, JsonOptions);
            File.WriteAllText(tempPath, json);
            File.Move(tempPath, _preferencesFilePath, overwrite: true);
        }
        catch
        {
            // Non-fatal: failing to write preferences should not interrupt document save/open
        }
    }
}
