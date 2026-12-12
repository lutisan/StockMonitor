using StockMonitor.Services;

namespace StockMonitor.Tests;

/// <summary>
/// Unit tests for <see cref="LocalizationService"/> verifying English and Slovak <c>.resx</c> lookups,
/// live property-change notification on language switch, and graceful fallbacks.
/// </summary>
public sealed class LocalizationServiceTests
{
    /// <summary>
    /// Verifies that switching <see cref="LocalizationService.CurrentLanguage"/> between EN and SK
    /// resolves distinct translated strings from <c>Strings.resx</c> and <c>Strings.sk.resx</c>
    /// and raises <c>Item[]</c> property change notifications for XAML bindings.
    /// </summary>
    [Fact]
    public void CurrentLanguage_SwitchBetweenEnAndSk_ResolvesTranslationsAndRaisesIndexerNotification()
    {
        // Arrange
        LocalizationService service = new();
        List<string?> changedProps = [];
        service.PropertyChanged += (_, e) => changedProps.Add(e.PropertyName);

        string enTitle = service["Btn_SaveLotOverrides"];
        Assert.False(string.IsNullOrWhiteSpace(enTitle));
        Assert.NotEqual("Btn_SaveLotOverrides", enTitle);

        // Act: switch to Slovak
        service.CurrentLanguage = "SK";
        string skTitle = service["Btn_SaveLotOverrides"];

        // Assert: Slovak string is loaded and Item[] notification fired
        Assert.Equal("SK", service.CurrentLanguage);
        Assert.False(string.IsNullOrWhiteSpace(skTitle));
        Assert.NotEqual("Btn_SaveLotOverrides", skTitle);
        Assert.NotEqual(enTitle, skTitle);
        Assert.Contains("Item[]", changedProps);
    }

    /// <summary>
    /// Verifies that unsupported language codes fall back to English (<c>EN</c>),
    /// and unknown resource keys return the key name rather than throwing.
    /// </summary>
    [Fact]
    public void InvalidLanguageAndMissingKey_FallbackGracefully()
    {
        LocalizationService service = new() { CurrentLanguage = "SK" };

        // Act: assign unsupported language code
        service.CurrentLanguage = "DE";

        // Assert: normalized to EN
        Assert.Equal("EN", service.CurrentLanguage);
        Assert.Equal("NonExistent_Resource_Key", service.Get("NonExistent_Resource_Key"));
        Assert.Equal(string.Empty, service.Get("   "));
    }

    /// <summary>
    /// Verifies <c>Strings.resx</c> and <c>Strings.sk.resx</c> define the same keys, so no Slovak text silently falls
    /// back to English, and that both translations of a format string use the same placeholders.
    /// </summary>
    [Fact]
    public void EnglishAndSlovakResources_DefineTheSameKeysAndPlaceholders()
    {
        System.Resources.ResourceManager resources =
            new("StockMonitor.Resources.Strings", typeof(LocalizationService).Assembly);
        Dictionary<string, string> english = ReadStrings(resources, System.Globalization.CultureInfo.InvariantCulture);
        Dictionary<string, string> slovak = ReadStrings(resources, System.Globalization.CultureInfo.GetCultureInfo("sk"));

        Assert.NotEmpty(english);
        Assert.Equal(english.Keys.Order(StringComparer.Ordinal), slovak.Keys.Order(StringComparer.Ordinal));
        Assert.All(english, entry => Assert.True(
            Placeholders(entry.Value).SetEquals(Placeholders(slovak[entry.Key])),
            $"Placeholders differ for {entry.Key}."));

        static Dictionary<string, string> ReadStrings(System.Resources.ResourceManager resources, System.Globalization.CultureInfo culture)
        {
            System.Resources.ResourceSet set = resources.GetResourceSet(culture, createIfNotExists: true, tryParents: false)
                ?? throw new InvalidOperationException($"No resources for '{culture.Name}'.");
            return set.Cast<System.Collections.DictionaryEntry>()
                .Where(e => e.Value is string)
                .ToDictionary(e => (string)e.Key, e => (string)e.Value!);
        }

        static HashSet<string> Placeholders(string text) =>
            System.Text.RegularExpressions.Regex.Matches(text, @"\{\d+\}").Select(m => m.Value).ToHashSet();
    }
}
