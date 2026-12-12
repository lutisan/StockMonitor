# StockMonitor

## Background

To get a clear overview of my investments, the built-in features of the XTB app didn't quite meet my needs. While services like Yahoo Finance and similar platforms exist, I initially turned to Google Drive and built a spreadsheet to automatically calculate the profit for each ticker, along with dividend yields and taxation. However, I wasn't comfortable storing my financial data in the cloud on Google Drive, nor did I want to keep manually entering data into a spreadsheet.

Over the course of two days, I built **StockMonitor** using almost pure vibe coding, followed by manual design adjustments, a final code review, and refactoring. A full user manual and architecture overview follow below.

> **Disclaimer:** This application is not intended to be a showcase of vibe coding—it is simply a lightweight tool built for personal use. No guarantees are made regarding its functionality, and the displayed financial or tax figures may not be accurate. Nothing in this application constitutes financial or tax advice.

## Introduction

**StockMonitor** is a Windows desktop portfolio analytics application built with **.NET 10**, **WPF**, **Syncfusion Essential Studio for WPF (`31.1.17`)**, and **`CommunityToolkit.Mvvm`**. It tracks open and closed stock/ETF lots, multi-currency valuations with date-exact European Central Bank (ECB) exchange rates, live Yahoo Finance quotes and price history, dividend withholding tax rules, encrypted local JSON storage, a runtime plugin system for broker importers (`*.import.dll`) and report exporters (`*.export.dll`), and an optional read-only **MCP server** that lets AI assistants on your computer answer questions about the open portfolio.

## At a Glance

Import your broker report once, click **Sync Yahoo & ECB Rates**, and StockMonitor shows what you own, what it is worth today in your chosen currency, how much you earned on prices and dividends, and how much tax was withheld. Everything is calculated on your computer and saved in one JSON file, which you can protect with a password.

The application has five tabs. The screenshots below show the built-in demo portfolio (**File → Demo**, account `DEMO-0001`) in the default `Windows11Dark` theme.

**1. Positions (Open & Closed)**: every lot you hold or have sold, grouped by company. Select a row to see its daily price chart and to edit its details, manual prices, dividend tax override and notes.

![Positions tab: daily price chart of the selected lot, its editable details, and the grouped positions grid](docs/images/tab-1-positions.png)

**2. Summary & Overview**: totals for invested money, market value, capital gain, net dividends, total profit and return, allocation charts by company and by country, and one summary row per instrument.

![Summary tab: total cards, allocation donut charts by company and country, and the per-instrument summary grid](docs/images/tab-2-summary.png)

**3. Dividends**: net dividends and withholding tax per year, and a list of every payment with gross amount, tax rate, tax, net amount and yield.

![Dividends tab: yearly net dividends vs. withholding tax chart and the dividend payments list](docs/images/tab-3-dividends.png)

**4. Portfolio History**: portfolio value, invested capital and cumulative net dividends over time, with quarterly snapshots below.

![Portfolio History tab: value, invested capital and cumulative dividends chart over time and the snapshots table](docs/images/tab-4-history.png)

**5. Tickers, Tax Rules, Cash Flow & Settings**: how broker tickers map to Yahoo Finance symbols, withholding tax rates per country, and every cash operation from the broker report.

![Settings tab: ticker mappings, withholding tax rules by country, and the cash operations list](docs/images/tab-5-settings.png)

Each tab is described in detail in [6. Workspace Tabs Guide](#6-workspace-tabs-guide).

---

## Table of Contents

- [At a Glance](#at-a-glance)
- [Part 1 — User Manual](#part-1--user-manual)
  - [1. Getting Started](#1-getting-started)
  - [2. Managing Portfolio Files & Encryption](#2-managing-portfolio-files--encryption)
  - [3. Importing Broker Reports](#3-importing-broker-reports)
  - [4. Exporting Reports & Charts](#4-exporting-reports--charts)
  - [5. Live Market Data, Currencies, Language & Themes](#5-live-market-data-currencies-language--themes)
  - [6. Workspace Tabs Guide](#6-workspace-tabs-guide)
  - [7. Keyboard Shortcuts & Chart Interactions](#7-keyboard-shortcuts--chart-interactions)
  - [8. MCP Server for AI Assistants](#8-mcp-server-for-ai-assistants)
- [Part 2 — Software Architecture](#part-2--software-architecture)
  - [1. Solution Map & Project Dependencies](#1-solution-map--project-dependencies)
  - [2. MVVM, DI & UI Layer](#2-mvvm-di--ui-layer)
  - [3. Plugin Architecture (`PluginLoader` & `AssemblyLoadContext`)](#3-plugin-architecture-pluginloader--assemblyloadcontext)
  - [4. Creating a Custom Import or Export Plugin](#4-creating-a-custom-import-or-export-plugin)
  - [5. Data Priority, Market APIs & Calculation Engine](#5-data-priority-market-apis--calculation-engine)
  - [6. Persistence & Document Encryption](#6-persistence--document-encryption)
  - [7. Build, Licensing & Automated Testing](#7-build-licensing--automated-testing)
  - [8. MCP Server: Architecture & Security](#8-mcp-server-architecture--security)
  - [9. Project Evolution](#9-project-evolution)

---

# Part 1 — User Manual

## 1. Getting Started

When you launch **StockMonitor**:
- On first startup, StockMonitor loads your last opened portfolio JSON file (or initializes `%LocalAppData%\StockMonitor\portfolio.json` from the bundled seed dataset if no portfolio exists yet).
- The **top bar** gives one-click access to:
  - **File** menu (file operations, password encryption, Import plugins, Export plugins, MCP server, Demo portfolio, Exit)
  - **Sync Yahoo & ECB Rates** (fetches live stock quotes, historical daily prices, and live/historical ECB exchange rates)
  - **My Currency** (`EUR`, `USD`, `CZK`, `CHF`, `GBP`)
  - **Language** (`EN` English / `SK` Slovak — updates all labels, headers, and tooltips live)
  - **Theme** (21 Syncfusion visual themes)
  - Live portfolio counters (**Account**, **Open Lots**, **Closed Lots**, **Tickers**)
- The **bottom status bar** displays the currently active JSON file path, a progress indicator during background tasks, an execution timer, status messages, and (while it is on) the MCP server address.

---

## 2. Managing Portfolio Files & Encryption

All file actions live under the **File** menu:

| Action | Shortcut | Description |
|---|---|---|
| **New** | `Ctrl+N` | Creates a fresh, empty portfolio document pre-populated with default country withholding tax rules. |
| **Open...** | `Ctrl+O` | Opens any saved `.json` portfolio file. If the file is encrypted, StockMonitor prompts for its password. |
| **Demo** | — | Loads an anonymized multi-asset demo portfolio (US & EU stocks, bonds, and ETFs) as an unsaved document for exploration. |
| **Save** | `Ctrl+S` | Saves the current portfolio to disk (preserving encryption if a password is set). |
| **Save As...** | `Ctrl+Shift+S` | Saves the portfolio to a new `.json` file path. |
| **Password...** | — | Sets, changes, or removes password encryption for the current portfolio file. |
| **Exit** | `Alt+F4` | Closes the application (prompts to Save, Discard, or Cancel if there are unsaved changes). |

### Password-Protected Portfolios
- Use **File → Password...** to protect a portfolio file with a password.
- Encryption uses **AES-256-GCM** with a key derived via **PBKDF2-HMAC-SHA256**.
- Passwords are **never saved to disk** and are cleared from memory when you close the document or exit the app.
- To change or remove protection on an encrypted document, enter the current password first (leave the new password empty to save unencrypted).

---

## 3. Importing Broker Reports

Open **File → Import** to see all installed import plugins discovered automatically from the `Imports\` folder.

- **XTB Report (`.xlsx` / `.csv`)** *(built-in plugin)*:
  - Imports **Closed Positions**, **Open Positions**, and **Cash Operations** (dividends paired with withholding taxes, deposits, withdrawals, free-funds interest, and fees) from XTB xStation Excel workbooks or CSV exports.
  - Automatically populates **Dynamic Ticker Mappings** (broker ticker → Yahoo Finance symbol, country code, and currency).
- **Importing into a non-empty portfolio**:
  - StockMonitor asks whether you want to **Replace Current Content** or **Add to Current Content**.
  - Even when replacing broker-imported rows, **manual lots**, **personal comments/notes**, **manual tax overrides**, and **manual-locked ticker mappings** are preserved.

---

## 4. Exporting Reports & Charts

Open **File → Export** to see all installed export plugins discovered automatically from the `Exports\` folder:

| Export Format | Output | Contents |
|---|---|---|
| **Excel Workbook (`.xlsx`)** | Multi-sheet Excel file | 5 worksheets: **Positions**, **Dividends**, **Portfolio History**, **Dividend Tax Rules**, and a **Charts** dashboard with **4 native interactive Excel charts** (*Portfolio Value vs. Active Invested*, *Open Holdings Allocation*, *Total Profit/Loss by Ticker*, and *Annual Net Dividends*). |
| **PDF Report (`.pdf`)** | Landscape A4 PDF | **Page 1:** 2×2 vector chart dashboard (*Portfolio Value vs. Active Invested*, *Open Holdings Allocation*, *Total Profit/Loss by Ticker*, *Annual Net Dividends*). **Page 2+:** Paginated tables with repeating headers for *Positions*, *Dividends*, *Portfolio History*, and *Dividend Tax Rules*. |
| **CSV Report (`.csv`)** | UTF-8 CSV file | Complete tabular export of all position lots in both native and selected base currency. |

---

## 5. Live Market Data, Currencies, Language & Themes

- **Sync Yahoo & ECB Rates**: Click in the top menu bar to fetch:
  - Latest stock/ETF quotes and daily historical price candles from Yahoo Finance.
  - Current and transaction-date-exact exchange rates from the ECB (Frankfurter API), cached locally so offline reopening stays fast.
- **Selectable Base Currency**: Switch between `EUR`, `USD`, `CZK`, `CHF`, and `GBP` at any time. All costs, valuations, capital P/L, dividends, cash flows, summaries, and historical curves recalculate automatically.
- **Language Switching**: Toggle between **EN** (English) and **SK** (Slovak) live without restarting.
- **Visual Themes**: Choose from 21 Syncfusion themes (`Windows11Dark`, `Windows11Light`, `FluentDark`, `FluentLight`, `Material3Dark`, `Material3Light`, `Office2019*`, `VisualStudio*`, `Metro`, `Blend`, `Saffron`, `Lime`).

---

## 6. Workspace Tabs Guide

Screenshots of all five tabs are in [At a Glance](#at-a-glance).

### Tab 1 — Positions (Open & Closed)
- **Top-Left Pane (`Stock Price Chart & Lot Details` / `Yahoo Finance Page`)**:
  - **Stock Price Chart**: Interactive daily close price chart for the currently selected lot with crosshair trackball, mouse-wheel zoom, X-axis drag-to-zoom, and right-click zoom Undo/Redo/Reset.
  - **Selected Lot Details Sidebar**: Edit company name, ticker, Yahoo symbol, country, currency, manual price overrides, manual dividend tax rate, and multi-line personal notes/comments.
  - **Yahoo Finance Page (Full Width)**: Embedded Chromium (**WebView2**) browser showing `https://finance.yahoo.com/quote/{Symbol}` directly inside the app, with *Reload* and *Open in External Browser* buttons.
  - Resizable horizontal and vertical splitters (`SfGridSplitter`) with one-click collapse buttons.
- **Bottom Pane (Positions Grid)**:
  - Grouped by **Company Name** with group summaries and overall table summaries, frozen leading columns, sorting, and column filtering.
  - **Inline Cell Editing**: Edit fields (company name, ticker, currency, category, open/close dates, quantity, open/close/current price, manual tax override, comment) directly inside grid cells—StockMonitor automatically recalculates affected metrics and marks manual price overrides visually.
  - **Profit Sparkline Column**: Custom high-performance zero-baseline column sparkline coloring positive returns green and negative returns red.
  - Toolbar controls for **Status Filter** (`All`, `Open Only`, `Closed Only`), live **Search**, **Expand All / Collapse All**, **Add New Position**, and **Delete Selected Position**.

### Tab 2 — Summary & Overview
- **KPI Cards**: Open Invested, Open Market Value, Capital Gain/Loss (with Closed Realized breakdown), Net Dividends (with Withholding Tax breakdown), Total Profit (with Free-Funds Interest), and Total Return % (with Cash Deposits).
- **Visual Charts**: Allocation charts by company/instrument and by country, plus aggregated per-ticker summary grid.

### Tab 3 — Dividends
- **Annual & Instrument Dividend Charts** visualizing gross/net dividend income and share breakdown.
- **Dividends Ledger**: Complete history of cash dividends (both broker-reported and Yahoo Finance fallback) with pay date, dividend per share, gross amount, tax rate %, withholding tax, net amount in base currency, linked position ID, and source indicator. Yahoo Finance rows are dated by their ex-dividend date and appear only where the broker report has no payment for that dividend yet (for example a dividend paid after the report, or one on a manually added position).

### Tab 4 — Portfolio History
- **Historical Performance Chart**: Tracks *Total Portfolio Value*, *Active Invested Capital*, and *Cumulative Net Dividends* over time with trackball tooltips, X-axis drag-to-zoom, and right-click Zoom Undo/Redo/Reset.
- **History Snapshots Table**: Date-indexed portfolio metrics including cumulative deposits, active invested capital, market value, realized capital P/L, cumulative net dividends, total value, total profit, and return %.

### Tab 5 — Tickers, Tax Rules, Cash Flow & Settings
- **Dynamic Ticker Mappings (Top-Left)**: Editable table mapping broker tickers to Yahoo Finance symbols, categories, countries, and currencies. Check **Manual Lock** to prevent future broker imports from overwriting a custom mapping.
- **Withholding Tax Rules by Country (Top-Right)**: Editable standard vs. applied treaty tax rates by country code, with Add / Delete / Reset / Save & Recalculate buttons and an automatic validation memo flagging any active portfolio tickers that need country/tax verification.
- **All Imported Cash Operations (Bottom)**: Full ledger of deposits, withdrawals, free-funds interest, dividends, withholding taxes, purchases/sales, and fees converted to your base currency on each operation's exact date.

---

## 7. Keyboard Shortcuts & Chart Interactions

| Input | Action |
|---|---|
| `Ctrl+N` | New empty portfolio |
| `Ctrl+O` | Open portfolio JSON file |
| `Ctrl+S` | Save current portfolio |
| `Ctrl+Shift+S` | Save portfolio as new file |
| `Alt+F4` | Exit application |
| **Mouse Wheel** on charts | Zoom X-axis in/out |
| **Left-Drag on X-Axis label bar** | Draw horizontal selection overlay to zoom into a specific date range |
| **Right-Click on chart** | Context menu: *Reset Zoom (100%)*, *Undo Zoom*, *Redo Zoom* |

---

## 8. MCP Server for AI Assistants

StockMonitor can let an AI assistant on your computer read the portfolio that is open in the app, through the [Model Context Protocol](https://modelcontextprotocol.io) (MCP). You can then ask the assistant questions such as *"List my open positions"* or *"What did I receive in dividends in 2025, net of tax?"*. Any MCP client that runs on your computer can connect; Claude Code is used as the example below.

- **Read-only**: the assistant can read positions, dividends, cash operations, portfolio history, tax rules and ticker mappings. It cannot change, import, save or sync anything.
- **Off by default**: nothing listens until you turn the server on.
- **Your data goes to the assistant's AI provider**: the server accepts connections only from your own computer, but whatever the assistant reads becomes part of your conversation and is sent to its provider (for example Anthropic for Claude, Google for Gemini, OpenAI for Codex). Turn the server on only if you are comfortable with that.

### Turning the Server On and Off
1. Choose **File → MCP server → Turn on...** and confirm.
2. While the server runs, the status bar shows **MCP: 127.0.0.1:5123**.

StockMonitor remembers the choice: the server starts with the app until you choose **File → MCP server → Turn off**.

### Connecting an Assistant
Choose **File → MCP server → Copy client setup** and pick your assistant. StockMonitor copies the command or configuration with the server address and your access token filled in. The menu item's tooltip, and the status bar after copying, say where to run or paste it.

| Assistant | What to do with the copied text |
|---|---|
| **Claude Code** | Run the command in a terminal. |
| **Claude Desktop** | Quit Claude Desktop from its tray icon, add the `stockmonitor` entry to `mcpServers` in `claude_desktop_config.json`, then start Claude Desktop again. The file is in `%LOCALAPPDATA%\Claude-Data\claude_pzs8sxrjxfjjc\` for the Microsoft Store app and in `%APPDATA%\Claude\` for other installs. Needs [Node.js](https://nodejs.org), because Claude Desktop connects through the `mcp-remote` bridge. |
| **Google Antigravity** | Run the `agy` command in a terminal. The Antigravity IDE uses the same setting. |
| **Gemini CLI** | Run the command in a terminal. |
| **OpenAI Codex** | Add the section to `%USERPROFILE%\.codex\config.toml`. |
| **GitHub Copilot** | Add the entry to `mcpServers` in `%USERPROFILE%\.copilot\mcp-config.json`. |
| **Other MCP client** | Enter the URL (`http://127.0.0.1:5123/mcp`), the Streamable HTTP transport and the `Authorization` header in the client's settings. |

If a configuration file already exists, add the `stockmonitor` entry next to the existing entries instead of replacing the file. Keep these files private: they contain your access token.

**ChatGPT and Claude's custom connectors cannot connect.** They reach MCP servers from their provider's cloud, which cannot reach a server that listens only on your computer. Use OpenAI Codex, Claude Code or Claude Desktop instead.

### Access Token
Every request must carry the access token that StockMonitor created the first time you turned the server on; the copied setup includes it. Turning the server off and on again keeps the same token.

If the token may have leaked (for example you shared a configuration file), choose **File → MCP server → Regenerate access token...**. Assistants that use the old token lose access immediately. Copy the client setup again for every assistant you use; for Claude Code, first run `claude mcp remove stockmonitor --scope user`.

### What the Assistant Can Read

| Tool | Returns |
|---|---|
| `get_app_state` | Open file, base currency, report date, last market sync, and record counts |
| `get_portfolio` | Summary totals, allocations, and every lot (open and closed), filterable by status and ticker |
| `get_portfolio_history` | Daily, weekly or monthly portfolio value, invested capital, dividends, profit and return |
| `list_dividends` | Dividend payments with withholding tax, plus totals per year |
| `list_cash_operations` | Deposits, withdrawals, interest, fees and the other imported cash operations |
| `list_tax_rules` | Dividend withholding-tax rules by country |
| `list_ticker_mappings` | Broker ticker → Yahoo Finance symbol, country and currency |
| `resolve_ticker` | How a broker ticker would be mapped |

Amounts are given in the portfolio's base currency, and lots also in their own currency. The tools return the values already in the app and never start a sync, so choose **Sync Yahoo & ECB Rates** first if you want current prices.

### Troubleshooting

| Symptom | What to do |
|---|---|
| Status bar shows **MCP: port 5123 not available** | Another program uses the port. Close it and turn the server off and on again, or set another port in `appconfig.json` next to `StockMonitor.exe` (`{ "Mcp": { "Port": 6000 } }`), restart StockMonitor, and copy the client setup again. |
| The assistant reports *401* or an invalid token | The token was regenerated. Copy the client setup again. |
| The assistant reports that StockMonitor *is busy* | StockMonitor is running a long task, such as a sync or a password prompt. Ask again when it finishes. Results marked `isStale` come from just before the task started. |
| The assistant reports that StockMonitor *has not finished loading a portfolio* | No portfolio is loaded yet, for example an encrypted file is still waiting for its password. |
| The assistant cannot connect | Check that StockMonitor is running and the server is on. Use `127.0.0.1`, not `localhost`: the server listens on IPv4 only. |

---

# Part 2 — Software Architecture

## 1. Solution Map & Project Dependencies

The solution ([StockMonitor.slnx](StockMonitor.slnx)) consists of **7 projects**:

| Project | Target | Output | Responsibility |
|---|---|---|---|
| **StockMonitor.Core** | `net10.0` | `StockMonitor.Core.dll` | Shared domain models (`PortfolioDocument`, `PositionLot`, `DividendRecord`, `AccountCashFlowRecord`, `PortfolioHistoryPoint`, `CountryTaxRule`, `TickerMapping`, `AppSettings`), plugin contracts (`IImportService`, `IExportService`), and shared `TickerMappingHelper`. |
| **StockMonitor** | `net10.0-windows` (WPF) | `StockMonitor.exe` | Desktop host application: DI composition root (`App.xaml.cs`), `MainViewModel`, 5 WPF views, custom behaviors/controls, `PluginLoader`, market/FX/calculation/storage/crypto/localization services, and the read-only MCP server (`Mcp/`). |
| **StockMonitor.Export.Default** | `net10.0-windows` | `Exports\StockMonitor.Export.Default.export.dll` | Export plugin providing `ExcelExportService` (Syncfusion XlsIO + 4 native Excel charts) and `CsvExportService`. |
| **StockMonitor.Export.Pdf** | `net10.0-windows` | `Exports\StockMonitor.Export.Pdf.export.dll` | Export plugin providing `PdfExportService` and `PdfChartRenderer` (Syncfusion PDF landscape report + 2×2 vector chart dashboard). |
| **StockMonitor.Import.Xtb** | `net10.0-windows` | `Imports\StockMonitor.Import.Xtb.import.dll` | Import plugin providing `XtbWorkbookImportService` (parses XTB `.xlsx`/`.xls`/`.csv` reports via Syncfusion XlsIO). |
| **StockMonitor.Tests** | `net10.0-windows` | Unit test assembly | xUnit test suite covering calculations, crypto, storage, preferences, localization, Yahoo/FX providers (with stubbed HTTP), XTB parsing, dynamic `PluginLoader` discovery/execution, and the MCP server (end to end through the MCP SDK client). |
| **StockMonitor.UiTests** | `net10.0-windows` | UI test assembly | FlaUI (UIA3) automated end-to-end desktop tests against an isolated `STOCKMONITOR_DATA_DIR`. |

```mermaid
flowchart TD
    Core["StockMonitor.Core\n(Models, IImportService, IExportService,\nTickerMappingHelper)"]
    Host["StockMonitor (WPF Host)\n(App DI, MainViewModel, Views,\nPluginLoader, Calculation/FX/Yahoo/Crypto)"]
    ExpDef["StockMonitor.Export.Default.export.dll\n(ExcelExportService + CsvExportService)"]
    ExpPdf["StockMonitor.Export.Pdf.export.dll\n(PdfExportService + PdfChartRenderer)"]
    ImpXtb["StockMonitor.Import.Xtb.import.dll\n(XtbWorkbookImportService)"]
    Tests["StockMonitor.Tests (xUnit)"]
    UiTests["StockMonitor.UiTests (FlaUI UIA3)"]

    Host -->|Compile-time ref| Core
    ExpDef -->|Compile-time ref\nPrivate=false| Core
    ExpPdf -->|Compile-time ref\nPrivate=false| Core
    ImpXtb -->|Compile-time ref\nPrivate=false| Core

    Host -.->|Runtime AssemblyLoadContext\nExports/*.export.dll| ExpDef
    Host -.->|Runtime AssemblyLoadContext\nExports/*.export.dll| ExpPdf
    Host -.->|Runtime AssemblyLoadContext\nImports/*.import.dll| ImpXtb

    Tests --> Host
    Tests --> ImpXtb
    UiTests --> Host
```

> **Decoupled Host Compilation:** `StockMonitor.csproj` references the 3 plugin projects with `ReferenceOutputAssembly="false"` solely for MSBuild build ordering and post-build copying into `Exports\` and `Imports\`. The host application has **zero compile-time assembly references** to any concrete importer or exporter implementation.

---

## 2. MVVM, DI & UI Layer

- **Dependency Injection ([App.xaml.cs](StockMonitor/App.xaml.cs))**:
  - Uses `Microsoft.Extensions.DependencyInjection` as the single unified container.
  - Registers core singletons (`IFileDialogService`, `AppPreferencesService`, `FrankfurterFxRateProvider`, `YahooFinanceMarketDataProvider`, `PortfolioStorageService`, `PortfolioCalculationService`, `MainViewModel`), the MCP server services (`McpServerOptions`, `PortfolioSnapshotService`, `McpServerHost`, `McpAccessViewModel`; see [section 8](#8-mcp-server-architecture--security)), transient `MainWindow`, and dynamically discovered plugins via `PluginLoader`.
  - Global unhandled exception handlers (`DispatcherUnhandledException`, `AppDomain.UnhandledException`, `TaskScheduler.UnobservedTaskException`) write diagnostics to `%LocalAppData%\StockMonitor\crash.log` and present an actionable error dialog with an *Open Log in Explorer* button.
- **ViewModel ([MainViewModel.cs](StockMonitor/ViewModels/MainViewModel.cs))**:
  - Built on `CommunityToolkit.Mvvm` (`ObservableObject`, `[ObservableProperty]`, `[RelayCommand]`).
  - Completely decoupled from WPF windows/dialogs via `IFileDialogService` (implemented by `WpfFileDialogService`).
  - Tracks dirty state across all editable `PositionLot`, `TickerMapping`, and `CountryTaxRule` entities (`INotifyPropertyChanged`), triggering debounced inline recalculations when values are edited directly in the grid.
  - Runs all I/O, network fetches, imports, exports, and portfolio recalculations asynchronously with live elapsed-time tracking (`RunWithStatusTimerAsync`).
- **Views & Custom Behaviors**:
  - `MainWindow.xaml` hosts the `MenuAdv` bar, `TabControlExt` with 5 modular `UserControl` views (`PositionsView`, `SummaryView`, `DividendsView`, `HistoryView`, `SettingsView`), and status bar.
  - [ChartAxisDragZoomBehavior.cs](StockMonitor/Behaviors/ChartAxisDragZoomBehavior.cs): Attached behavior rendering a semi-transparent `Adorner` selection band when dragging across a chart's X-axis bar, paired with Undo/Redo zoom history stacks in `MainViewModel`.
  - [ProfitSparklineControl.cs](StockMonitor/Behaviors/ProfitSparklineControl.cs): Custom lightweight `FrameworkElement` rendering green/red zero-baseline return columns inside grid cells.
  - [MvvmBehaviors.cs](StockMonitor/Behaviors/MvvmBehaviors.cs) & [GridColumnHelp.cs](StockMonitor/Behaviors/GridColumnHelp.cs): Bindable `SfSkinManager` theming, WebView2 source binding, grid filter clearing, group expand/collapse triggers, space-grouped axis labels, and localized column header tooltips.
- **Localization ([LocalizationService.cs](StockMonitor/Services/LocalizationService.cs))**:
  - Reactive singleton indexer (`LocalizationService.Instance[key]`) backed by `Resources/Strings.resx` (EN) and `Resources/Strings.sk.resx` (SK), raising `PropertyChanged("Item[]")` on language switch.

---

## 3. Plugin Architecture (`PluginLoader` & `AssemblyLoadContext`)

Plugin discovery is handled by a single generic loader in [PluginLoader.cs](StockMonitor/Services/PluginLoader.cs) using .NET's built-in `System.Runtime.Loader.AssemblyLoadContext` and `AssemblyDependencyResolver` (no MEF or external plugin framework required):

```csharp
PluginLoader.RegisterImportPlugins(services); // scans Imports\*.import.dll -> IImportService
PluginLoader.RegisterExportPlugins(services); // scans Exports\*.export.dll -> IExportService
```

### How It Works
1. **Fast Filtered Scanning**: Only inspects files matching `*.import.dll` (in the app directory and `Imports\`) or `*.export.dll` (in the app directory and `Exports\`), skipping all Syncfusion and .NET framework assemblies at startup.
2. **Isolated Load Context with Shared Contracts**: Each plugin DLL loads in its own `PluginAssemblyLoadContext`:
   - `StockMonitor.Core`, `CommunityToolkit.Mvvm`, and `Syncfusion.*` delegate to `AssemblyLoadContext.Default`. This guarantees:
     - **Type identity** for `IImportService`, `IExportService`, and all `StockMonitor.Models` types.
     - **Unified Syncfusion licensing** — `SyncfusionLicenseProvider.RegisterLicense(...)` registered in `App.xaml.cs` automatically applies to plugins using `Syncfusion.XlsIO` or `Syncfusion.Pdf`.
   - Any **plugin-private dependencies** (e.g., a third-party CSV/PDF/broker SDK) are resolved in isolation via `AssemblyDependencyResolver` using the plugin's `.deps.json`.
3. **Unified DI Registration**: Every concrete public implementation of `TService` is registered as a singleton via `ActivatorUtilities.CreateInstance(sp, pluginType)`, so plugins work with parameterless constructors or can optionally inject host DI services.
4. **Dynamic UI Binding**: `MainViewModel` injects `IEnumerable<IImportService>` and `IEnumerable<IExportService>`, and `MainWindow.xaml` automatically populates **File → Import** and **File → Export** submenus from those collections.

---

## 4. Creating a Custom Import or Export Plugin

You can add a new broker importer (e.g., Interactive Brokers, Trading 212) or export format (e.g., JSON, HTML, Tax Statement) **without recompiling `StockMonitor`**:

1. Create a `.NET 10` class library project with `<EnableDynamicLoading>true</EnableDynamicLoading>` and an assembly name ending in `.export` or `.import`:
   ```xml
   <Project Sdk="Microsoft.NET.Sdk">
     <PropertyGroup>
       <TargetFramework>net10.0-windows</TargetFramework>
       <AssemblyName>MyBroker.import</AssemblyName>
       <EnableDynamicLoading>true</EnableDynamicLoading>
     </PropertyGroup>

     <ItemGroup>
       <ProjectReference Include="..\StockMonitor.Core\StockMonitor.Core.csproj">
         <Private>false</Private>
         <ExcludeAssets>runtime</ExcludeAssets>
       </ProjectReference>
     </ItemGroup>
   </Project>
   ```
   *(If your plugin also uses Syncfusion `31.1.17`, add `<PackageReference Include="Syncfusion.UI.WPF.NET" Version="31.1.17"><ExcludeAssets>runtime</ExcludeAssets></PackageReference>`.)*
2. Implement `IImportService` (from [IImportService.cs](StockMonitor.Core/Services/IImportService.cs)) or `IExportService` (from [IExportService.cs](StockMonitor.Core/Services/IExportService.cs)).
3. Copy the compiled `MyBroker.import.dll` (and its `.deps.json` plus any private dependencies) into `Imports\` (or `Exports\` for `*.export.dll`) next to `StockMonitor.exe`.
4. Launch StockMonitor—your plugin appears automatically in **File → Import** or **File → Export**.

---

## 5. Data Priority, Market APIs & Calculation Engine

### Data Priority Hierarchy
1. **Manual User Overrides** (manual open/close/current prices, manual dividend tax rates, locked ticker mappings, personal comments) always take highest priority.
2. **Broker-Imported Records** (executed trade prices, broker purchase/sale values, recorded dividends and withholding taxes) take priority over API estimates.
3. **Live Market & FX APIs** fill live quotes, historical OHLCV price candles, current and historical FX rates, and fallback dividends.

### Core Services
- **[YahooFinanceMarketDataProvider.cs](StockMonitor/Services/YahooFinanceMarketDataProvider.cs)**: Queries Yahoo Finance chart endpoints (`query1.finance.yahoo.com/v8/finance/chart/{symbol}`) for live quotes, daily OHLCV history, and dividend events, with local JSON caching. Yahoo dates a dividend by its ex-dividend date, while brokers book it on the later pay date, so a Yahoo dividend is added to a lot only if no broker payment of that lot falls between 7 days before and 100 days after the ex-date; each broker payment covers at most one Yahoo dividend.
- **[FrankfurterFxRateProvider.cs](StockMonitor/Services/FrankfurterFxRateProvider.cs)**: Fetches live and transaction-date-exact ECB exchange rates from `api.frankfurter.dev/v1/`, persisting fetched date tables to `fx_rates_by_date.json` (no hardcoded FX tables).
- **[PortfolioCalculationService.cs](StockMonitor/Services/PortfolioCalculationService.cs)**: Computes native and base-currency costs, market values, realized/unrealized capital P/L, dividend allocations to active lot holding intervals, withholding tax rules, 30-day profit sparklines, ticker/country summaries, and historical portfolio valuation curves.

---

## 6. Persistence & Document Encryption

- **[PortfolioStorageService.cs](StockMonitor/Services/PortfolioStorageService.cs)**: Async JSON read/write with `SemaphoreSlim` concurrency protection, automatic seeding from `Data\xtb_seed.csv` via the discovered `"xtb"` `IImportService`, and `STOCKMONITOR_DATA_DIR` environment variable override for isolated test runs.
- **[AppPreferencesService.cs](StockMonitor/Services/AppPreferencesService.cs)**: Persists last opened file path and UI shell preferences in `%LocalAppData%\StockMonitor\`.
- **[DocumentCryptoService.cs](StockMonitor/Services/DocumentCryptoService.cs)**:
  - Wraps serialized JSON in an authenticated envelope encrypted with **AES-256-GCM** (random 12-byte nonce + 16-byte authentication tag).
  - Derives 256-bit keys via **PBKDF2-HMAC-SHA256** (`Rfc2898DeriveBytes.Pbkdf2`) with random 16-byte salt.
  - Holds derived key bytes inside a disposable `DocumentEncryptionKey` (never keeping plaintext passwords as immutable strings) and zeroes key memory via `CryptographicOperations.ZeroMemory` on disposal and window close.

---

## 7. Build, Licensing & Automated Testing

### Prerequisites
- **.NET 10 SDK** (`net10.0` / `net10.0-windows`) on Windows.
- **Syncfusion Essential Studio for WPF `31.1.17`** (installed locally in `C:\Program Files (x86)\Syncfusion\Essential Studio\WPF\31.1.17\ToolboxNuGetPackages` or available via NuGet).
- **WebView2 Runtime** (pre-installed on Windows 11 / modern Windows 10) for the embedded Yahoo Finance browser tab.

### Syncfusion Licensing
- Set the `SYNCFUSION_LICENSE_KEY` environment variable before running or building.
- `App.xaml.cs` resolves the key from `SYNCFUSION_LICENSE_KEY` (or optional build-time `AssemblyMetadataAttribute` injected by `StockMonitor.csproj` when `SYNCFUSION_LICENSE_KEY` is present during build). License keys are never hardcoded or committed to source control.

### Building the Solution
```powershell
# Restore & build full solution (all 7 projects)
dotnet build StockMonitor.slnx

# Offline build using local caches only
dotnet build StockMonitor.slnx --no-restore
```

> `Directory.Build.props` sets `<MSBuildEnableWorkloadResolver>false</MSBuildEnableWorkloadResolver>` to prevent unrelated Mono/MAUI workload resolver errors on WPF-only machines.

### Running Automated Tests
```powershell
# Run all xUnit unit, plugin & MCP tests (no internet access; the MCP tests use a server on 127.0.0.1)
dotnet test StockMonitor.Tests\StockMonitor.Tests.csproj

# Run FlaUI (UIA3) desktop UI end-to-end tests (uses isolated temp STOCKMONITOR_DATA_DIR)
dotnet test StockMonitor.UiTests\StockMonitor.UiTests.csproj
```

### Regenerating the README Screenshots
The images in `docs/images/` come from `ReadmeScreenshotTests` in `StockMonitor.UiTests`. The test is skipped unless `STOCKMONITOR_SCREENSHOTS_DIR` names the output folder:

```powershell
$env:STOCKMONITOR_SCREENSHOTS_DIR = "$PWD\docs\images"
dotnet test StockMonitor.UiTests\StockMonitor.UiTests.csproj --filter "FullyQualifiedName~ReadmeScreenshotTests"
Remove-Item Env:STOCKMONITOR_SCREENSHOTS_DIR
```

- The test starts its own StockMonitor window in an isolated temporary data folder, so your own portfolio is never opened. It loads **File → Demo**, checks that the account is `DEMO-0001`, runs **Sync Yahoo & ECB Rates** (internet access needed), and saves one PNG per tab.
- The window opens maximized, so the image size follows your screen. The test captures the window with Win32 `PrintWindow` and selects tabs with clicks posted to the window, so other windows covering it never appear in the images and your mouse cursor does not move.
- Look through the images before you commit them: prices, dividends and dates change with every sync.

---

## 8. MCP Server: Architecture & Security

The [`StockMonitor/Mcp/`](StockMonitor/Mcp) folder embeds a read-only MCP server in the WPF process: Kestrel on `127.0.0.1`, [`ModelContextProtocol.AspNetCore`](https://www.nuget.org/packages/ModelContextProtocol.AspNetCore) `2.4.1`, stateless Streamable HTTP at `/mcp`. Tool contracts, threading design and the test plan are in [docs/MCP_INTEGRATION_PLAN.md](docs/MCP_INTEGRATION_PLAN.md).

```
StockMonitor.exe
 └─ McpServerHost ── Kestrel on http://127.0.0.1:{port}
     ├─ McpRequestGuard     Host/Origin check (403), then bearer token (401)
     └─ MapMcp("/mcp")      eight read-only tools (Mcp/Tools/*.cs)
         └─ PortfolioSnapshotService ──(UI thread, when idle)──▶ MainViewModel / PortfolioDocument
              └─ PortfolioSnapshotBuilder → immutable DTOs (Mcp/Dtos/*.cs)
```

### Components

| Component | Responsibility |
|---|---|
| [McpServerHost.cs](StockMonitor/Mcp/McpServerHost.cs) | Owns the `WebApplication` (`CreateSlimBuilder`); binds `IPAddress.Loopback` only. `StartAsync` throws `IOException` when the port is in use; `App.OnExit` stops the server (2 s graceful, 3 s hard limit). |
| [McpRequestGuard.cs](StockMonitor/Mcp/McpRequestGuard.cs) | Middleware that runs before `MapMcp`: Host/Origin rules, then the bearer token. |
| [PortfolioSnapshotService.cs](StockMonitor/Mcp/PortfolioSnapshotService.cs), [DocumentActivityGate.cs](StockMonitor/Services/DocumentActivityGate.cs) | Consistent snapshots of the open document (see below). |
| [PortfolioSnapshotBuilder.cs](StockMonitor/Mcp/PortfolioSnapshotBuilder.cs) | Pure mapping of the document to DTO records. Tools never return model objects. The summary comes from `PortfolioSummaryCalculator`, the same code as the Summary tab. |
| [Mcp/Tools/](StockMonitor/Mcp/Tools) | The eight tools. Filters, paging (`limit` default 500, maximum 5000; `offset`) and argument validation are in `ToolArguments`; an invalid argument becomes a tool error that lists the valid values. |
| [McpAccessViewModel.cs](StockMonitor/ViewModels/McpAccessViewModel.cs) | **File → MCP server** menu and status-bar indicator. It is separate from `MainViewModel` because the server reads through `MainViewModel`, which would otherwise create a dependency cycle. |
| [McpClientSetup.cs](StockMonitor/Mcp/McpClientSetup.cs) | The text copied for each client. Adding a client means one entry in `All` plus a `Tip_McpSetup_{Id}` string in both `.resx` files. |
| [AppPreferencesService.cs](StockMonitor/Services/AppPreferencesService.cs) | `McpEnabled` (default `false`) and `McpToken` in `app_preferences.json`. |
| [McpServerOptions.cs](StockMonitor/Mcp/McpServerOptions.cs), [AppConfiguration.cs](StockMonitor/Services/AppConfiguration.cs) | Port from `appconfig.json` (`Mcp:Port`, default `5123`), overridable with the environment variable `STOCKMONITOR_Mcp__Port`. An invalid value falls back to `5123` and adds a warning to the status-bar tooltip. |

### Security Model
- **Loopback only**: Kestrel listens on `127.0.0.1`; the bind address is deliberately not configurable.
- **Browser and DNS-rebinding protection**: `Host` must be `127.0.0.1` or `localhost` on the configured port, and `Origin` must be absent or a loopback origin (`Origin: null` is rejected). Failures get 403 before the token is checked.
- **Bearer token**: 32 random bytes from `RandomNumberGenerator`, Base64Url-encoded (43 characters), created when the server is first turned on. It is stored in `app_preferences.json` under `%LocalAppData%\StockMonitor\` (or `STOCKMONITOR_DATA_DIR`), protected by the Windows user profile but not encrypted. The guard reads the token for every request and compares it in constant time (`CryptographicOperations.FixedTimeEquals`), so a regenerated token applies immediately. A missing, repeated or wrong `Authorization` header gets 401 with `WWW-Authenticate: Bearer`; with no stored token, every request is rejected. The token is never logged; it leaves the app only through **Copy client setup**.
- **Off by default** in every build. Turning it on needs a confirmation that says what assistants can read and that it is sent to their AI provider.
- **Read-only tools**: every tool is annotated read-only and non-destructive, and no tool writes to the document. Error messages never contain portfolio data.
- **Encrypted portfolios**: tools read only the decrypted document in memory; the password and `DocumentEncryptionKey` never reach the MCP layer.

### Data Consistency
The document is changed on several threads (recalculation, imports and market sync run off the UI thread), while MCP requests arrive on Kestrel threads. `MainViewModel` counts every document operation in `DocumentActivityGate`, and a snapshot is copied on the UI thread only when no operation is running. `PortfolioSnapshotService` waits up to 10 seconds; after that it returns the previous snapshot marked `isStale: true`, or a "busy" tool error if there is none. Until the first portfolio has loaded, tools return a "not loaded" error instead of an empty portfolio.

### Testing
- `McpServerHostTests` starts a real server on a free port and calls it through the SDK's `McpClient` and `HttpClientTransport`: all eight tools listed as read-only and called, invalid arguments, 401 and 403 rules, port conflicts.
- `McpToolsTests`, `PortfolioSnapshotBuilderTests`, `PortfolioSnapshotServiceTests`, `McpAccessViewModelTests`, `McpClientSetupTests` and `McpServerOptionsTests` cover filters and paging, snapshot mapping and staleness, the menu commands, the copied client setup, and configuration.
- Manual check with [MCP Inspector](https://github.com/modelcontextprotocol/inspector): run `npx @modelcontextprotocol/inspector`, choose **Streamable HTTP**, enter `http://127.0.0.1:5123/mcp`, and add the header `Authorization: Bearer <token>` (from **Copy client setup → Other MCP client**).

---

## 9. Project Evolution

Key milestones from the repository history:
1. **Initial Foundation** (`a221a17`, `ef21707`): Core 5-tab WPF portfolio tracker, XTB workbook/CSV ingestion, Yahoo Finance quotes, Frankfurter ECB FX engine, and dividend tax rules.
2. **Testing & Recalculation Reliability** (`5c5c33a`, `4f243e4`): Added comprehensive xUnit backend suite and FlaUI UIA3 end-to-end desktop test suite; fixed auto-recalculation edge cases.
3. **Encrypted Portable Documents** (`6ebc5f7`): Added multi-file `New` / `Open` / `Save` / `Save As` / `Demo` workflows with AES-256-GCM + PBKDF2 password encryption.
4. **Menu Polish, Inline Editing & Tax Rules** (`6b6fd21`, `e3710ea`, `54b0c37`, `0d21edc`): Moved actions to top `MenuAdv` bar, enabled direct inline grid cell editing with live recalculation, and enhanced country tax rule management and validation memos.
5. **Visual & Chart Upgrades** (`541428e`, `63f6b5e`): Added X-axis drag-to-zoom with Undo/Redo zoom history, improved chart tooltips/formatting, and introduced the custom green/red zero-baseline `ProfitSparklineControl`.
6. **NuGet Migration & Documentation** (`a36ada9`, `68f3964`): Standardized Syncfusion `31.1.17` NuGet package references and XML API documentation across projects.
7. **Modular Plugin Architecture & Chart Exports** (`01de578`, `37f4fa0` and current): Extracted `StockMonitor.Core`, built the unified `AssemblyLoadContext`-based `PluginLoader`, moved Excel/CSV (`StockMonitor.Export.Default.export.dll`), PDF (`StockMonitor.Export.Pdf.export.dll`), and XTB import (`StockMonitor.Import.Xtb.import.dll`) into independent plugins, added native Excel charts and a 2×2 vector PDF chart dashboard, and generalized UI menus (`File → Import` / `File → Export`) beyond XTB.
8. **MCP Server for AI Assistants** (`fcb0da1` … `09b29bf`): Embedded a read-only MCP server (Kestrel on loopback, `ModelContextProtocol.AspNetCore`) with eight portfolio tools, bearer-token access, and a **File → MCP server** menu that copies the setup for seven clients. Its first real use found Yahoo dividends counted a second time next to the broker's payments; this was fixed by matching Yahoo's ex-dividend dates to the broker's pay dates.
