# StockMonitor — Agent & Developer Context Guide

> **Purpose**: Hand-off and context reference for starting a new Antigravity conversation directly inside the `C:\Users\lutis\source\repos\StockMonitor` workspace.

---

## 1. Quick Start for New Conversations

When opening `C:\Users\lutis\source\repos\StockMonitor` in Antigravity, paste this prompt into your new conversation:

```text
Read AGENTS.md, docs/ARCHITECTURE_AND_HANDOFF.md, and docs/PREHLAD3_SPECIFICATION.md to load the project context, Syncfusion 31.1.17 offline build rules, and current implementation status. For work on the MCP server, also read docs/MCP_INTEGRATION_PLAN.md.
```

---

## 2. Environment & Build Rules (Critical)

1. **Target Framework**: `.NET 10.0` (`net10.0-windows`) WPF application.
2. **Syncfusion Version**: Locally installed **Syncfusion Essential Studio for WPF `31.1.17`**.
   - Local NuGet fallback folder: `C:\Program Files (x86)\Syncfusion\Essential Studio\WPF\31.1.17\ToolboxNuGetPackages` (configured via `C:\Program Files (x86)\NuGet\Config\Syncfusion Toolbox for WPF.config`).
   - Local precompiled assemblies: `C:\Program Files (x86)\Syncfusion\Essential Studio\WPF\31.1.17\precompiledassemblies\net9.0\`.
   - **Do NOT upgrade Syncfusion packages to newer online versions (`33.x`)** and do not run online `dotnet add package` against `nuget.org` unless requested.
3. **Offline Build Command**:
   ```powershell
   dotnet build "C:\Users\lutis\source\repos\StockMonitor\StockMonitor\StockMonitor.csproj" --no-restore
   ```
   *(If package assets need refresh, use `dotnet build --ignore-failed-sources` so local cache + Syncfusion Toolbox folder are used cleanly).*
4. **Syncfusion Component Skills**:
   - Installed locally in `.agents/skills/syncfusion-wpf-*` (`datagrid`, `charts`, `range-selector`, `sparkline`, `tabcontrol`, `gridsplitter`, `theming`, `licensing`, `busy-indicator`).
5. **Licensing**:
   - `App.xaml.cs` reads `SYNCFUSION_LICENSE_KEY` from environment variables at startup. Never hardcode or commit license keys in source files.
6. **Locked build output**: if the user's running StockMonitor or Visual Studio locks `bin\Debug` (MSB3027/MSB3021), do not stop their processes. Build and test into a separate folder instead:
   ```powershell
   dotnet build StockMonitor.Tests\StockMonitor.Tests.csproj --artifacts-path <temp folder> --ignore-failed-sources
   dotnet test StockMonitor.Tests\StockMonitor.Tests.csproj --artifacts-path <temp folder> --no-build
   ```

---

## 3. Solution Map

`StockMonitor.slnx` holds 7 projects. All target `net10.0-windows` except `StockMonitor.Core` (`net10.0`).

- `StockMonitor.Core/`: shared models and plugin contracts, referenced by the host and every plugin.
  - `Models/PortfolioDocument.cs`: root aggregate saved as one JSON file (account, report date, settings, ticker mappings, tax rules, lots, dividends, cash flows).
  - `Models/PositionLot.cs`: open and closed lots with manual price locks (`IsOpenPriceManual`, `IsClosePriceManual`), manual dividend tax rate, comment, `Source`, and native and base-currency metrics.
  - `Models/DividendRecord.cs`: dividends from the broker report (`IsFromBrokerReport`) or from Yahoo, with withholding tax; `IsTaxAdjustment` marks standalone tax corrections.
  - `Models/AccountCashFlowRecord.cs`: cash operations; the same file holds `PortfolioHistoryPoint`, `StockPricePoint`, `AllocationSlice` and `PortfolioTreeMapItem`.
  - `Models/CountryTaxRule.cs`, `Models/TickerMapping.cs` (`IsManualOverride` locks a mapping against imports), `Models/AppSettings.cs` (`BaseCurrency`, `Language`, `ThemeName`, `LastMarketSyncUtc`).
  - `Models/Enums.cs`: `DataSource`, `PositionStatus`, `PositionFilterMode`, `CashOperationType`.
  - `Services/IImportService.cs`, `Services/IExportService.cs`: plugin contracts. `Services/TickerMappingHelper.cs`: maps broker tickers such as `AAPL.US`, `SXR8.DE`, `CEZ.CZ` to Yahoo symbols, countries and currencies.
- `StockMonitor/`: the WPF host, `StockMonitor.exe`.
  - `App.xaml.cs`: DI composition root, Syncfusion license, crash log, MCP server start and stop.
  - `MainWindow.xaml`: menu bar (File, Sync Yahoo & ECB Rates, currency, language, theme, portfolio counters), 5 tabs and status bar.
  - `Views/`: `PositionsView`, `SummaryView`, `DividendsView`, `HistoryView`, `SettingsView` (one per tab).
  - `ViewModels/MainViewModel.cs`: document state, commands, recalculation, filtering, chart zoom history, theme, currency and language switching. `ViewModels/McpAccessViewModel.cs`: MCP menu and status-bar indicator.
  - `Services/YahooFinanceMarketDataProvider.cs`: quotes, daily price history and dividends from `query1.finance.yahoo.com/v8/finance/chart/{symbol}`; Yahoo dividends are dated by ex-dividend date and skipped when the broker report already has the payment.
  - `Services/FrankfurterFxRateProvider.cs`: current and historical ECB rates from `api.frankfurter.dev`, cached in `fx_rates_by_date.json`.
  - `Services/PortfolioCalculationService.cs` (`RecalculateAll`, `BuildPortfolioHistory`) and `Services/PortfolioSummaryCalculator.cs` (summary totals shared by the Summary tab and the MCP server).
  - `Services/PortfolioStorageService.cs`: reads and writes portfolio JSON and resolves the data directory (`STOCKMONITOR_DATA_DIR` override). `Services/DocumentCryptoService.cs`: AES-256-GCM with PBKDF2 keys for password-protected files.
  - `Services/AppPreferencesService.cs`: `app_preferences.json` (last file and folder, MCP switch and token). `Services/AppConfiguration.cs`: `appconfig.json` plus `STOCKMONITOR_` environment variables.
  - `Services/PluginLoader.cs`: loads `Imports\*.import.dll` and `Exports\*.export.dll` in isolated `AssemblyLoadContext`s. `Services/LocalizationService.cs`: EN/SK strings from `Resources/Strings.resx` and `Resources/Strings.sk.resx`.
  - `Services/DocumentActivityGate.cs`, `Services/IFileDialogService.cs` / `WpfFileDialogService.cs` (dialogs, confirmations, clipboard).
  - `Behaviors/`: chart X-axis drag zoom, profit sparkline column, theme and WebView2 binding helpers, grid column tooltips, space-grouped number formatting.
  - `Mcp/`: read-only MCP server for AI assistants (see section 4). `appconfig.json`: MCP port.
  - `Data/xtb_seed.csv`: seed dataset imported on first start when no portfolio exists yet.
- `StockMonitor.Import.Xtb/`: `XtbWorkbookImportService` (XTB `.xlsx`/`.xls`/`.csv` reports: closed and open positions, cash operations, dividends paired with withholding tax), copied to `Imports\`.
- `StockMonitor.Export.Default/`: `ExcelExportService` (workbook with native Excel charts) and `CsvExportService`, copied to `Exports\`.
- `StockMonitor.Export.Pdf/`: `PdfExportService` and `PdfChartRenderer`, copied to `Exports\`.
- `StockMonitor.Tests/`: xUnit unit tests. HTTP is stubbed (no internet access); MCP tests run a real server on `127.0.0.1`.
- `StockMonitor.UiTests/`: FlaUI (UIA3) end-to-end tests against an isolated `STOCKMONITOR_DATA_DIR`. A post-build step copies the host's `Imports\` and `Exports\` next to the test output's `StockMonitor.exe`. Syncfusion `TabItemExt` ignores UIA Invoke and selection, so `SelectMainTab` posts a mouse click to the window. `ReadmeScreenshotTests` regenerates `docs/images/tab-*.png` from the demo portfolio and is skipped unless `STOCKMONITOR_SCREENSHOTS_DIR` is set (README Part 2 section 7).

The host references the plugin projects only for build order and copying (`ReferenceOutputAssembly="false"`), never at compile time.

Data files live in `%LocalAppData%\StockMonitor\`, or in `STOCKMONITOR_DATA_DIR` when it is set: `portfolio.json` (default document), `app_preferences.json`, `fx_rates_by_date.json`, `YahooCache\` and `crash.log`.

---

## 4. MCP Server Rules

The design, tool contracts and status are in `docs/MCP_INTEGRATION_PLAN.md`; README Part 1 section 8 is the user guide and Part 2 section 8 the architecture and security model.

1. **Read-only.** Version 1 has no tool that changes data, imports, saves, switches currency or starts a sync. Do not add one without the user asking, and keep every tool's `ReadOnly = true, Destructive = false` annotations.
2. **Read through snapshots.** Tools get data only from `PortfolioSnapshotService` and return DTO records from `Mcp/Dtos/`. Never read `PortfolioDocument` or `MainViewModel` from a tool directly: the document changes on other threads.
3. **Security stays as built.** Bind to `127.0.0.1` only (not configurable), keep the Host/Origin check before the bearer-token check, and never log, display or put the token in a status message. The server stays off by default.
4. **Client-agnostic wording.** MCP works with any client: name Claude, Gemini or Codex only as examples in user-facing text, and keep EN (`Strings.resx`) and SK (`Strings.sk.resx`) keys and placeholders identical (`LocalizationServiceTests` checks this).
5. **Adding a tool**: put it in a class in `Mcp/Tools/` (a new class needs its own `WithTools<...>()` call in `McpServerHost`), add it to the exact tool list in `McpServerHostTests.AllTools_AreListedAsReadOnly_AndCallableThroughSdkClient`, add filter tests to `McpToolsTests`, and document it in the plan (section 4) and the README tool table.
6. **Adding a client to Copy client setup**: add an entry to `McpClientSetup.All` and a `Tip_McpSetup_{Id}` string in both `.resx` files, then update the id list in `McpAccessViewModelTests` and add an exact-format test to `McpClientSetupTests`. Use only formats from the client's current documentation.
7. **Package**: `ModelContextProtocol.AspNetCore` `2.4.1` is in the local NuGet cache. Do not upgrade it online unless the user asks.
8. **Manual check**: `npx @modelcontextprotocol/inspector`, Streamable HTTP, `http://127.0.0.1:5123/mcp` (not `localhost`: IPv4 only), header `Authorization: Bearer <token>`.
