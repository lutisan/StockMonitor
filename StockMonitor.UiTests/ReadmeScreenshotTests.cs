using System.IO;
using FlaUI.Core.Tools;
using StockMonitor.UiTests.Fixtures;

namespace StockMonitor.UiTests;

/// <summary>
/// Regenerates the README screenshots of the five main tabs from the anonymized demo portfolio (account <c>DEMO-0001</c>).
/// Opt-in: the test is skipped unless <see cref="OutputDirVariable"/> names the folder to write the PNG files to.
/// It starts its own StockMonitor window in an isolated data folder, so the user's real portfolio is never opened,
/// and it needs internet access for the Yahoo Finance and ECB sync that fills the charts.
/// </summary>
[Collection("FlaUI screenshots")]
public sealed class ReadmeScreenshotTests
{
    /// <summary>Environment variable naming the output folder, normally <c>docs\images</c> in the repository.</summary>
    public const string OutputDirVariable = "STOCKMONITOR_SCREENSHOTS_DIR";

    private const string DemoAccountNumber = "DEMO-0001";

    private static readonly (int TabIndex, string FileName)[] MainTabs =
    [
        (0, "tab-1-positions.png"),
        (1, "tab-2-summary.png"),
        (2, "tab-3-dividends.png"),
        (3, "tab-4-history.png"),
        (4, "tab-5-settings.png")
    ];

    /// <summary>
    /// Loads the demo portfolio, syncs Yahoo Finance and ECB data, and saves one PNG per main tab.
    /// </summary>
    [ScreenshotFact]
    public void CaptureMainTabs_FromDemoPortfolio()
    {
        string outputDir = Path.GetFullPath(Environment.GetEnvironmentVariable(OutputDirVariable)!);
        Directory.CreateDirectory(outputDir);

        using StockMonitorAppFixture app = new();
        app.AssertNoErrorDialogOpen();

        // File > Demo: the same anonymized data as an unsaved document, so the status bar shows no local file path.
        RunAndWait(app, () => app.InvokeMenuItem("MenuFile", "MenuItemDemo"), TimeSpan.FromMinutes(1));
        Assert.Equal(DemoAccountNumber, app.FindById("TxtAccountNumber").Name);

        // Sync Yahoo & ECB Rates: current quotes, price history and Yahoo dividends for the charts.
        RunAndWait(app, () => StockMonitorAppFixture.Invoke(app.FindById("BtnSyncMarket")), TimeSpan.FromMinutes(5));
        app.AssertNoErrorDialogOpen();
        Assert.Equal(DemoAccountNumber, app.FindById("TxtAccountNumber").Name);

        IntPtr hwnd = app.MainWindow.Properties.NativeWindowHandle.Value;
        foreach ((int tabIndex, string fileName) in MainTabs)
        {
            app.SelectMainTab(tabIndex);
            app.WaitUntilNotBusy(TimeSpan.FromMinutes(1));
            app.AssertNoErrorDialogOpen();

            // Let chart series and grid virtualization finish drawing.
            Thread.Sleep(TimeSpan.FromSeconds(3));

            string filePath = Path.Combine(outputDir, fileName);
            WindowCapture.SaveAsPng(hwnd, filePath);
            Assert.True(new FileInfo(filePath).Length > 0, $"Screenshot '{filePath}' is empty.");
        }

        app.SelectMainTab(0);
    }

    /// <summary>Starts an operation, waits for the status-bar progress indicator to appear, then for it to disappear.</summary>
    private static void RunAndWait(StockMonitorAppFixture app, Action start, TimeSpan timeout)
    {
        start();
        Retry.WhileFalse(() => app.IsBusy, TimeSpan.FromSeconds(5), TimeSpan.FromMilliseconds(100));
        app.WaitUntilNotBusy(timeout);
        Assert.False(app.IsBusy, $"StockMonitor was still busy after {timeout}.");
    }
}

/// <summary>
/// A <see cref="FactAttribute"/> that is skipped unless <see cref="ReadmeScreenshotTests.OutputDirVariable"/> is set,
/// so ordinary UI test runs never rewrite the README images.
/// </summary>
public sealed class ScreenshotFactAttribute : FactAttribute
{
    /// <summary>Initializes a new instance of the <see cref="ScreenshotFactAttribute"/> class.</summary>
    public ScreenshotFactAttribute()
    {
        if (string.IsNullOrWhiteSpace(Environment.GetEnvironmentVariable(ReadmeScreenshotTests.OutputDirVariable)))
        {
            Skip = $"Set {ReadmeScreenshotTests.OutputDirVariable} to an output folder (e.g. docs\\images) to regenerate the README screenshots.";
        }
    }
}
