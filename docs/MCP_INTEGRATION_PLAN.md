# MCP Integration Plan — StockMonitor (HTTP transport)

> **Goal**: let AI assistants that run on the user's computer (for example Claude Code, Gemini CLI, OpenAI Codex or
> GitHub Copilot) read the portfolio that is currently open in StockMonitor while the app is running, through an MCP
> server embedded in the WPF process and served over local Streamable HTTP. MCP is client-agnostic; Claude is used as
> the example in the text below.
>
> **Status**: branch `v2/mcp-server`.
> - Done: NuGet package + ASP.NET Core framework reference, `appconfig.json` with configurable port (section 2a);
>   phase 2 data layer (section 3); phase 1 HTTP host with `get_app_state`, Host/Origin guard, started in Debug
>   builds only (section 5).
> - Done: phase 3 tools (`get_portfolio`, `get_portfolio_history`, `list_cash_operations`, `list_dividends`,
>   `list_tax_rules`, `list_ticker_mappings`, `resolve_ticker`) with filters and paging; list envelopes use
>   `capturedAtUtc` + `isStale` (like `get_app_state`) instead of `generatedAtUtc`, and every list tool accepts
>   `limit`/`offset`. End-to-end SDK test calling every tool and manual Inspector check (v2.19.0) passed.
> - Done: phase 4 bearer token (401), **File > MCP server** submenu (turn on/off, **Copy client setup** for seven
>   clients (section 6), regenerate token), status-bar indicator, EN/SK strings. The server is off by default in
>   every build; the Debug-only start is gone. Manual check passed (menu, Inspector with the token, a real client).
> - Done: phase 6 docs (README Part 1 section 8 user guide and Part 2 section 8 architecture and security, AGENTS.md
>   section 4 rules, `docs/ARCHITECTURE_AND_HANDOFF.md` section 2.4).
> - The first real use found Yahoo dividends counted twice next to XTB payments (Yahoo dates by ex-dividend date);
>   fixed in `YahooFinanceMarketDataProvider` and verified with the real portfolio (2026-12-12).
> - Next: phase 5 manual checks 2 and 3 (encrypted portfolio, calls during a market sync).
>
> Version 1 is **read-only**.

---

## 1. Scope

### Tools (MCP "endpoints") in version 1

| # | Tool | What it returns | Source in the app |
|---|---|---|---|
| 0 | `get_app_state` | Opened file, encrypted/dirty flags, account number, report date, base currency, last market sync, counts, busy flag | `MainViewModel` (`StorageFilePath`, `IsEncrypted`, `IsDirty`, `AccountNumber`, `ReportDateUtc`, `SelectedBaseCurrency`, `IsBusy`) + `PortfolioDocument.Settings.LastMarketSyncUtc` |
| 1 | `get_portfolio` | The whole active portfolio: summary totals, allocations, and every lot (open and closed) | `PortfolioDocument.Lots` after `RecalculateAll`, summary from `PortfolioSummaryCalculator` |
| 2 | `list_cash_operations` | All imported cash operations | `PortfolioDocument.CashFlows` (`AccountCashFlowRecord`) |
| 3 | `list_tax_rules` | Dividend withholding-tax rules by country | `PortfolioDocument.TaxRules` (`CountryTaxRule`) |
| 4 | `list_ticker_mappings` | The dynamic ticker mapper: broker ticker → Yahoo symbol, country, currency, category, manual-override flag | `PortfolioDocument.TickerMappings` (`TickerMapping`) |
| 4b | `resolve_ticker` | How an arbitrary broker ticker would be mapped (existing mapping or suffix inference) | `TickerMappingHelper.Resolve(...)`, a pure lookup (never `ResolveOrUpsert`, so nothing is written) |
| 5 | `get_portfolio_history` | Daily portfolio curve (deposits, invested, market value, realized profit, dividends, interest, total value, total profit, return %) | `MainViewModel.PortfolioHistory` (`PortfolioHistoryPoint`, from `BuildPortfolioHistory`) |
| 6 | `list_dividends` | Dividend records (gross, withholding tax, net, rate, yield, spin-off/tax-adjustment flags) plus yearly totals | `PortfolioDocument.Dividends` (`DividendRecord`) + `YearlyDividendsChart` |

`get_app_state` was not in the original list; it is included because it was the motivating example
("publish active state of program, e.g. opened file") and every other tool depends on that context.

### Interpretation choices (confirm or correct)

- **"Whole active portfolio"** = every lot of the *currently opened document*, open and closed, with an optional
  `status` filter. It is **not** limited to open positions, and it ignores the UI's current grid filter/search.
- **Amounts** are reported in both native currency and the document's current base currency (`*Base` fields),
  exactly as the app computes them. Every response carries `baseCurrency` so Claude never guesses the unit.
- **Live prices**: tools return the prices already in memory. They do **not** trigger a Yahoo/ECB sync in v1.

### Out of scope for v1

- Any tool that changes data (editing lots, tax rules, mappings, importing, saving, switching currency).
- Triggering market sync.
- Remote access (anything other than `127.0.0.1`).
- Stdio / named-pipe transports (the tool classes stay transport-agnostic, so these can be added later).

---

## 2. Architecture

```
StockMonitor.exe (WPF, net10.0-windows)
 ├─ App.OnStartup ── builds app DI container (unchanged) ── MainWindow / MainViewModel
 └─ McpServerHost (new)
     └─ Kestrel on http://127.0.0.1:{port}
         ├─ McpRequestGuard        Host/Origin checks (403), then bearer token (401)
         └─ MapMcp("/mcp")         ModelContextProtocol.AspNetCore, Streamable HTTP, stateless
             └─ Tool classes ──▶ PortfolioSnapshotService ──(Dispatcher + recalc gate)──▶ MainViewModel / PortfolioDocument
                                      └─ PortfolioSnapshotBuilder (pure mapping to DTOs, unit-testable)
```

### 2a. Configuration (implemented)

`StockMonitor/appconfig.json` is copied next to `StockMonitor.exe`:

```json
{
  "Mcp": {
    "Port": 5123
  }
}
```

- `Services/AppConfiguration.cs` builds the configuration from `appconfig.json` (optional file) and then from
  environment variables with the `STOCKMONITOR_` prefix, so `STOCKMONITOR_Mcp__Port=6000` overrides the file.
- `Mcp/McpServerOptions.cs` reads `Mcp:Port`. A missing value uses 5123. A non-numeric or out-of-range value also
  uses 5123 and sets `ConfigurationWarning` (to be shown in the status bar), so a bad config never crashes the app.
- The bind address is fixed to `127.0.0.1` and is deliberately not configurable.
- `App.OnStartup` registers `IConfiguration` and `McpServerOptions` as singletons.
- `StockMonitor.csproj` no longer references `Microsoft.Extensions.DependencyInjection` directly, because the
  ASP.NET Core shared framework provides it (removes warning NU1510).
- Tests: `StockMonitor.Tests/McpServerOptionsTests.cs`.

### New files (`StockMonitor/Mcp/`)

| File | Responsibility |
|---|---|
| `McpServerHost.cs` | **Done.** Owns the `WebApplication` lifetime: `StartAsync` (throws `IOException` if the port is in use), `StopAsync`, `DisposeAsync`. Binds `IPAddress.Loopback` explicitly, stateless Streamable HTTP, server name/version/instructions, Debug-output logging at warning level. |
| `McpRequestGuard.cs` | **Done.** Host/Origin checks (403), then the bearer-token check (401 with `WWW-Authenticate: Bearer`, constant-time compare). Replaces the planned `McpAuthMiddleware`; it runs as inline middleware before `MapMcp`. `McpServerHost` takes a token provider that it calls for every request, so a regenerated token applies at once. |
| `McpServerOptions.cs` | **Done.** `Port` from `appconfig.json` (default `5123`). The on/off switch and token are user state, so they are persisted by `AppPreferencesService`, not in `appconfig.json`. |
| `PortfolioSnapshotService.cs` | **Done.** Returns a consistent `PortfolioSnapshot`; waits up to 10 s for running operations, then returns the last snapshot marked `IsStale`, or throws `PortfolioUnavailableException`. |
| `PortfolioSnapshotBuilder.cs` | **Done.** Pure mapping of `PortfolioReadContext` → `PortfolioSnapshot`. No WPF dependency. |
| `PortfolioSnapshot.cs` | **Done.** Immutable record holding app state, summary, allocations by ticker/country/currency, lots, cash operations, tax rules, ticker mappings, history, dividends, `CapturedAtUtc`, `IsStale`. |
| `PortfolioReadContext.cs` | **Done.** What `MainViewModel` hands the builder: document, history, file path, encrypted/unsaved flags, base currency, status message. |
| `IPortfolioReadSource.cs` | **Done.** Interface plus `DispatcherPortfolioReadSource`, which marshals reads to the UI thread at `Background` priority. Tests use a fake. |
| `PortfolioUnavailableException.cs` | **Done.** Derives from the SDK's `McpException`, so its message reaches Claude as a tool error. |
| `Dtos/*.cs` | **Done** for snapshot data: `AppStateDto`, `PortfolioSummaryDto`, `AllocationSliceDto`, `LotDto`, `HistoryPointDto`, `CashOperationDto`, `TaxRuleDto`, `TickerMappingDto`, `DividendDto`. Phase 3 adds `ListResult<T>`, `ResolvedTickerDto`, `DividendYearTotalDto`. |
| `Tools/AppStateTools.cs` | **Done.** `get_app_state` (read-only annotations, structured content). |
| `Tools/PortfolioTools.cs` | `get_portfolio`, `get_portfolio_history` |
| `Tools/CashTools.cs` | `list_cash_operations` |
| `Tools/DividendTools.cs` | `list_dividends` |
| `Tools/ReferenceDataTools.cs` | `list_tax_rules`, `list_ticker_mappings`, `resolve_ticker` |

### Modified files

| File | Change |
|---|---|
| `StockMonitor/StockMonitor.csproj` | **Done.** `<FrameworkReference Include="Microsoft.AspNetCore.App" />`, `<PackageReference Include="ModelContextProtocol.AspNetCore" Version="2.4.1" />`, `appconfig.json` copied to output. |
| `StockMonitor/App.xaml.cs` | **Done**: configuration, `McpServerOptions`, `IPortfolioReadSource`, `PortfolioSnapshotService`, `McpServerHost` (token provider = `AppPreferencesService.GetMcpToken`) and `McpAccessViewModel` registered. After `MainWindow.Show()`, `McpAccessViewModel.StartIfEnabledAsync` starts the host only if the user turned access on earlier. `OnExit` stops it (2 s graceful, 3 s hard limit, off the UI thread). |
| `StockMonitor/ViewModels/MainViewModel.cs` | **Done**: `DocumentActivityGate` entered by `RunWithStatusTimerAsync`, `ReloadFromDocumentAsync` and `RecalculateAndRefreshAsync`; `_hasLoadedDocument`; `internal ReadDocumentWhenIdleAsync`; summary now from `PortfolioSummaryCalculator`. The MCP commands and status text are **not** here (see `McpAccessViewModel`): the server reads the portfolio through `MainViewModel`, so `MainViewModel` depending on the server would be a dependency cycle. |
| `StockMonitor/ViewModels/McpAccessViewModel.cs` (new) | **Done.** Commands `ToggleAccess` (asks for confirmation before turning on), `RegenerateToken` (asks for confirmation), and `ClientSetups` (one `McpClientSetupItem` per client in `Mcp/McpClientSetup.cs`, each copying that client's setup); `StatusText`/`StatusToolTip` for the status bar (running, starting, port not available with the reason and what to do, other failure; `McpServerOptions.ConfigurationWarning` in the tooltip); `StatusMessageRequested`, which `MainWindow` forwards to the main status message. |
| `StockMonitor/Services/IFileDialogService.cs`, `WpfFileDialogService.cs` | **Done.** `ShowConfirmation` (Cancel is the default and Esc button) and `CopyToClipboard`. |
| `StockMonitor/Services/PortfolioSummaryCalculator.cs` (new) | **Done.** `PortfolioSummary` record and `Compute(doc)`, moved verbatim from `MainViewModel` (`SummarySnapshot` / `ComputeSummarySnapshot`). |
| `StockMonitor/Services/DocumentActivityGate.cs` (new) | **Done.** Thread-safe, nestable counter of document operations with `WaitForIdleAsync`. |
| `StockMonitor/Services/AppPreferencesService.cs` | **Done.** `McpEnabled` (default false) and `McpToken` in `AppPreferences`; `IsMcpEnabled`, `SetMcpEnabled`, `GetMcpToken`, `GetOrCreateMcpToken`, `RegenerateMcpToken`. The port stays in `appconfig.json` (section 2a), so there is no `McpPort` preference. |
| `StockMonitor/Mcp/McpClientSetup.cs` (new) | **Done.** The supported clients and the exact text each one needs (section 6). Adding a client means one entry here plus `Tip_McpSetup_{Id}` in both resource files; a test fails if the strings are missing. |
| `StockMonitor/MainWindow.xaml` | **Done.** File menu: **MCP server** submenu with **Turn on... / Turn off**, **Copy client setup** (one item per client, tooltip says where to run or paste it) and **Regenerate access token...** (the last two only while the server is on). Status bar: "MCP: 127.0.0.1:5123" indicator (`TxtMcpStatus`) while the server is on. |
| `StockMonitor/Resources/Strings.resx`, `Strings.sk.resx` | **Done.** EN and SK strings for the menu items, dialogs, status text and messages; `LocalizationServiceTests` now checks that both files have the same keys and placeholders. |
| `README.md`, `AGENTS.md`, `docs/ARCHITECTURE_AND_HANDOFF.md` | **Done.** README: user guide (Part 1 section 8), architecture and security (Part 2 section 8), solution map, DI and test entries, Yahoo dividend matching, project evolution. AGENTS.md: section 4 rules, solution-map entry, locked-build tip. Architecture handoff: section 2.4. |
| `StockMonitor.Tests/*` | New tests (section 7). |

---

## 3. Data consistency and threading

**Why this needs care.** The document is changed off the UI thread in several places, not only during
recalculation: `RecalculateAll` and `SynchronizeDocumentMappings` run in `Task.Run`, imports run in `Task.Run`,
and the Yahoo and Frankfurter providers update lots after `ConfigureAwait(false)`. UI edits change it on the UI
thread. MCP requests arrive on Kestrel threads. Reading `_document` directly from a tool could return half-updated values.

**Implemented design:**

1. **Never return model objects.** Tools return DTO records copied from the models. The models are
   `ObservableObject`s with `[JsonIgnore]` UI properties, and they keep changing after the call returns.
2. **One gate for every document operation.** `DocumentActivityGate` is a nestable counter. `MainViewModel`
   enters it in `RunWithStatusTimerAsync` (which wraps every command, sync, import, load and chart load),
   `ReloadFromDocumentAsync` and `RecalculateAndRefreshAsync`. Existing behaviour is unchanged: operations are not
   serialized or delayed, they are only counted.
3. **Copy on the UI thread when idle.** `DispatcherPortfolioReadSource` marshals the read to the UI thread at
   `Background` priority. `MainViewModel.ReadDocumentWhenIdleAsync` waits until the gate is idle, re-checks after
   every wait, then runs the builder synchronously. Operations start on the UI thread, so none can begin during
   the copy.
4. **Busy app.** `PortfolioSnapshotService` waits up to 10 s. After that it returns the last snapshot with
   `IsStale = true`, or throws `PortfolioUnavailableException` ("busy … try again shortly") if there is none.
   Long operations include a market sync and a password prompt while opening a file.
5. **Not loaded yet.** Until the first `ReloadFromDocumentAsync` completes, reads throw
   `PortfolioUnavailableException` instead of returning an empty portfolio.
6. **Encrypted files.** Tools read only the in-memory, already-decrypted document. The password and the
   `DocumentEncryptionKey` are not part of `PortfolioReadContext`.
7. **Cost.** Snapshots are built per request (hundreds of lots, cheap). A version-counter cache can be added later
   if profiling shows a need.

---

## 4. Tool contracts

General conventions:

- `snake_case` tool names, `[Description]` on every tool and parameter (Claude reads these to choose tools).
- JSON in camelCase; dates ISO-8601 (`yyyy-MM-dd` for dates, UTC `Z` for timestamps); decimals as JSON numbers;
  currency codes next to every amount group.
- List tools return a `ListResult<T>` envelope: `{ file, baseCurrency, generatedAtUtc, totalCount, returnedCount, items }`.
- List tools accept `limit` (default 500, max 5000) and `offset` (default 0). `totalCount` tells Claude whether to page.
- Unknown filter values (for example an unknown `type`) produce an error result that lists the valid values.

### 0. `get_app_state()` (implemented)
`{ state: { file, isEncrypted, hasUnsavedChanges, accountNumber, reportGeneratedUtc, baseCurrency, lastMarketSyncUtc, openLots, closedLots, tickers, cashOperations, dividends, statusMessage, appVersion }, capturedAtUtc, isStale }`
(there is no `isBusy`: a fresh snapshot is only taken when idle). Returned as JSON text and as structured content.

### 1. `get_portfolio(status = "all" | "open" | "closed", ticker?, includeLots = true, limit, offset)`
- `summary`: `openLotsCount, closedLotsCount, distinctInstrumentsCount, openInvestedBase, openMarketValueBase,
  openCapitalProfitBase, closedRealizedProfitBase, totalCapitalProfitBase, totalGrossDividendsBase,
  totalWithholdingTaxBase, totalNetDividendsBase, totalFreeFundsInterestBase, totalDepositsBase,
  totalOverallProfitBase, totalOverallReturnPercent` (from `PortfolioSummaryCalculator`, the same code the UI uses).
- `allocationByTicker`, `allocationByCountry`, `allocationByCurrency`: `{ label, valueBase, sharePercent }`, open
  lots only, every group (the UI chart shows only the top 14 instruments).
- `lots[]` (`LotDto`). `*Native` amounts are in `stockCurrency`, `*Base` amounts in the base currency:
  `id, externalPositionId, ticker, companyName, yahooSymbol, category, countryCode, stockCurrency, status, tradeType,
  quantity, openDate, closeDate, openPriceNative, closeOrCurrentPriceNative, currentMarketPriceNative,
  openCostNative, closeOrCurrentValueNative, capitalProfitLossNative, openPriceBase, closeOrCurrentPriceBase,
  openCostBase, closeOrCurrentValueBase, capitalProfitLossBase, capitalReturnPercent, grossDividendsBase,
  withholdingTaxBase, netDividendsBase, spinoffProceedsBase, totalProfitBase, totalReturnPercent,
  effectiveDividendTaxRatePercent, openCommission, closeCommission, secFee, financialTransactionTax, swap, rollover,
  stopLoss, takeProfit, isOpenPriceManual, isClosePriceManual, comment, source`.
  `PositionLot.GrossDividends` and `WithholdingTax` are already in the base currency, hence the `Base` suffix in the DTO.
- Excluded: sparkline points, UI-only properties, merged position IDs, broker EUR cross-check values.

### 2. `list_cash_operations(type?, ticker?, from?, to?, limit, offset)`
- `type` is one of the `CashOperationType` names; the list is generated from the enum.
- Item: `operationId, type, rawType, instrument, ticker, category, timeUtc, amountEur, amountBase, comment, product, positionId`.
- Sorted newest first, like the Cash tab.

### 3. `list_tax_rules(countryCode?)`
- Item: `countryCode, countryName, standardRatePercent, appliedRatePercent, isTaxUnknown, sampleTickers, notes`.

### 4. `list_ticker_mappings(ticker?, manualOnly = false)` and `resolve_ticker(ticker, category?)`
- Mapping item: `ticker, companyName, yahooSymbol, countryCode, currency, category, isManualOverride`.
- `resolve_ticker` returns `{ ticker, yahooSymbol, countryCode, currency, category, source: "mapping" | "inferred" }`.

### 5. `get_portfolio_history(from?, to?, interval = "daily" | "weekly" | "monthly")`
- Item: `date, cumulativeDepositsBase, cumulativeInvestedBase, holdingsMarketValueBase, realizedCapitalProfitBase,
  cumulativeNetDividendsBase, cumulativeNetInterestBase, totalPortfolioValueBase, totalProfitBase, totalReturnPercent`.
- `weekly` and `monthly` keep the last point of each period, so long histories stay small.

### 6. `list_dividends(ticker?, year?, from?, to?, includeTaxAdjustments = true, limit, offset)`
- Item: `id, ticker, companyName, category, payDate, dividendPerShareNative, nativeCurrency, grossAmountEur,
  withholdingTaxEur, netAmountEur, grossAmountBase, withholdingTaxBase, netAmountBase, taxRatePercent,
  annualizedYieldPercent, isSpinoff, isTaxAdjustment, source ("XTB Report" | "Yahoo API"), isPositionClosed, comment`.
- Envelope extra: `yearTotals[]` `{ year, grossBase, withholdingTaxBase, netBase }` computed over the filtered set.

---

## 5. Hosting and security

Implemented in `Mcp/McpServerHost.cs` (phase 1):

```csharp
WebApplicationBuilder builder = WebApplication.CreateSlimBuilder(new WebApplicationOptions
{
    ContentRootPath = AppContext.BaseDirectory,
    ApplicationName = typeof(McpServerHost).Assembly.GetName().Name
});
builder.Logging.ClearProviders();
builder.Logging.AddDebug();
builder.Logging.SetMinimumLevel(LogLevel.Warning);
builder.WebHost.ConfigureKestrel(k => k.Listen(IPAddress.Loopback, port)); // ignores ASPNETCORE_URLS
builder.Services.AddSingleton(_snapshotService);
builder.Services
    .AddMcpServer(s =>
    {
        s.ServerInfo = new Implementation { Name = "StockMonitor", Version = _appVersion };
        s.ServerInstructions = ServerInstructions; // explains Base/Native/Eur suffixes, staleness
    })
    .WithHttpTransport(http => http.Stateless = true)
    .WithTools<AppStateTools>();                // phase 3 adds the other tool classes here

WebApplication app = builder.Build();
app.Use(/* McpRequestGuard: 403 on bad Host/Origin */);
app.MapMcp("/mcp");
await app.StartAsync(ct);
```

- **Loopback only** (done): Kestrel listens on `IPAddress.Loopback`, never `0.0.0.0` or `*`.
- **Host/Origin checks** (done, `McpRequestGuard`): `Host` must be `127.0.0.1` or `localhost` on the configured port.
  `Origin` must be absent or an http(s) loopback origin; `Origin: null` (sandboxed frames, local files) is rejected
  because any web page can produce it. Rejections return 403 before MCP sees the request.
- **Token** (done): 32 random bytes (`RandomNumberGenerator`), Base64Url (43 characters), generated when access is
  first turned on and stored in `app_preferences.json` under `%LocalAppData%\StockMonitor\` (or `STOCKMONITOR_DATA_DIR`).
  **Regenerate access token...** replaces it after a confirmation; the old token stops working on the next request.
  The token is never logged or shown; it only leaves the app through **Copy client setup**. Checked in
  `McpRequestGuard` with a constant-time compare; a missing, repeated or wrong `Authorization` header gets 401, and
  Host/Origin are checked first, so a web page gets 403 either way. If no token exists, every request is rejected.
- **Off by default** (done), in every build. Turning it on is an explicit File-menu action that persists across
  restarts.
- **Failure handling** (done): a port conflict makes `StartAsync` throw `IOException`; the app keeps running, access
  stays on (so the next start retries), and the status bar shows "MCP: port 5123 not available", with the reason and
  what to do in the tooltip.
- **Logging**: warnings and errors go to the debugger output window (done). A `%LocalAppData%\StockMonitor\mcp.log`
  file is optional for phase 4.
- **Shutdown**: `App.OnExit` stops the server off the UI thread (2 s graceful, 3 s hard limit) (done).
- **Privacy** (done): whatever a tool returns is sent to the assistant's AI provider (for example Anthropic for
  Claude). Every time the server is turned on, a confirmation dialog says what clients can read, that it is sent to
  the provider, that nothing can be changed, and where the server listens
  (shown on each turn-on rather than only the first, since turning on is rare and needs no extra stored flag).

---

## 6. Connecting MCP clients

**File > MCP server > Copy client setup** copies the text below with the port and token filled in
(`Mcp/McpClientSetup.cs`, pinned by `McpClientSetupTests`). Formats follow each client's documentation as of
December 2026.

| Client | What is copied | Where it goes |
|---|---|---|
| Claude Code | `claude mcp add --transport http --scope user stockmonitor http://127.0.0.1:5123/mcp --header "Authorization: Bearer <token>"` | Run in a terminal. `--scope user` makes it available in every project. |
| Claude Desktop | `mcpServers` entry: `"command": "npx"`, `"args": ["-y", "mcp-remote", "<url>", "--header", "Authorization:${AUTH_HEADER}"]`, `"env": { "AUTH_HEADER": "Bearer <token>" }` | `claude_desktop_config.json`, added to the existing file next to `preferences`: `%LOCALAPPDATA%\Claude-Data\claude_pzs8sxrjxfjjc\` for the Microsoft Store app (where the December 2026 app keeps it; its Settings no longer has a Developer section or Edit Config button), `%APPDATA%\Claude\` for other installs. Quit Claude Desktop from the tray before editing, because it rewrites the file. Needs Node.js. The header value is in `env` because Claude Desktop on Windows does not escape spaces in `args` (mcp-remote README). Anthropic's help now describes only desktop extensions (`.mcpb`) for local servers, so this entry is not yet confirmed with a real Claude Desktop. |
| Google Antigravity | `agy mcp add --type http -H "Authorization: Bearer <token>" stockmonitor <url>` | Run in a terminal; writes `~/.gemini/config/mcp_config.json`, which the Antigravity IDE also reads. |
| Gemini CLI | `gemini mcp add --transport http --scope user --header "Authorization: Bearer <token>" stockmonitor <url>` | Run in a terminal. (For unpaid and Google One users, Gemini CLI was replaced by Antigravity CLI in June 2026.) |
| OpenAI Codex | `[mcp_servers.stockmonitor]` with `url = "<url>"` and `http_headers = { Authorization = "Bearer <token>" }` | `%USERPROFILE%\.codex\config.toml` (Codex CLI and IDE extension). |
| GitHub Copilot | `mcpServers` entry: `"type": "http"`, `"url"`, `"headers": { "Authorization": "Bearer <token>" }`, `"tools": ["*"]` | `%USERPROFILE%\.copilot\mcp-config.json` (Copilot in VS Code and the Copilot CLI). |
| Other MCP client | Name, URL, transport (Streamable HTTP) and the `Authorization` header as plain text | The client's settings (for example Cursor or Visual Studio). |

Not supported, because the connection is made from the provider's cloud and cannot reach `127.0.0.1`:
- **ChatGPT** (web): "ChatGPT connects to remote MCP servers"; it needs a public HTTPS URL or OpenAI's Secure MCP
  Tunnel, only supports OAuth or no authentication, and custom MCP servers are limited to Business and
  Enterprise/Edu plans. Use OpenAI Codex instead.
- **Claude custom connectors** (Settings > Connectors in Claude and Claude Desktop): "Claude connects to your remote MCP
  server from Anthropic's cloud infrastructure". Use the Claude Desktop entry above (local `mcp-remote` bridge).

After **Regenerate access token...**, update every client: for the command-based clients remove the server first
(for example `claude mcp remove stockmonitor --scope user`), for the file-based ones replace the token in the file.

---

## 7. Testing

**Unit tests** (`StockMonitor.Tests`, which already references the WPF project and has `InternalsVisibleTo`):
- **Done** `PortfolioSnapshotBuilderTests` (8 tests, data from `McpTestData`): summary equals the UI calculation,
  app state, native vs base lot amounts, lot ordering, allocations over open lots only and not truncated, empty
  document, ordering of cash/dividends/history/tax rules/mappings, snapshot independent of later document changes.
- **Done** `PortfolioSnapshotServiceTests` (7 tests): fresh snapshot when idle, busy error, stale fallback, caller
  cancellation, "not loaded" propagation, `DocumentActivityGate` nesting/idempotent dispose/cancellable wait.
- **Done** `McpServerHostTests` (43 tests): real Kestrel on a free loopback port called through the SDK's
  `McpClient` + `HttpClientTransport` with the bearer token: server name/version/instructions, `get_app_state` listed as read-only,
  camelCase JSON result, busy app reported as a tool error, all eight tools listed as read-only and each called with
  string/number/boolean filters (`AllTools_AreListedAsReadOnly_AndCallableThroughSdkClient`, which also checks that an
  invalid `status` is a tool error listing the valid values), hostile `Origin`/`Host` rejected with 403, port conflict
  throws `IOException`, stop releases the port, and 13 `McpRequestGuard` rule cases. Only the busy-app test shortens
  the snapshot wait timeout (200 ms); the others use the 10 s default, because the first read in a freshly built test
  process can exceed 200 ms and would be reported as busy. Phase 4 added: requests without a valid token (none, wrong,
  truncated, `Basic`, bare token) get 401 with a Bearer challenge; a regenerated token applies to the next request; a
  host without a token rejects everything; 12 bearer-rule cases and repeated `Authorization` headers for
  `McpRequestGuard`. Hostile `Origin`/`Host` without a token still get 403.
- **Done** `McpAccessViewModelTests` (9 tests, real host): off by default and nothing listens; declining the
  confirmation changes nothing; turning on starts a token-protected server and persists, turning off stops it; an
  earlier opt-in starts at launch without asking; port conflict shown and access kept on; regenerate locks out the old
  token (and can be declined); every client's setup copied with the live endpoint and token, status message names
  the client and never contains the token; clipboard failure reported.
- **Done** `McpClientSetupTests` (8 tests): exact text for each client (commands, TOML table, JSON entries parsed and
  checked, no spaces in Claude Desktop `args`), unique ids, and EN/SK menu name and instructions for every client.
- **Done** `AppPreferencesServiceTests` (4 new): access off and no token by default, also for older preference files;
  enabled flag and token persist; regenerate replaces the stored token.
- **Done** `McpToolsTests` (phase 3, run directly against snapshots): ticker matching, every tool's filters, paging
  (limit clamped to the maximum, invalid limit/offset, offset past the end returns an empty page with the total),
  date-range validation, weekly (ISO week) and monthly history downsampling applied after the date filter, dividend
  year totals that ignore paging but follow the filters, and `resolve_ticker` (stored mapping, inferred, required).

**Integration test** (**done**, `AllTools_AreListedAsReadOnly_AndCallableThroughSdkClient`): start `McpServerHost`
on a free port with a fake snapshot source, connect with the SDK's HTTP client transport (`ModelContextProtocol`
client, already a transitive dependency), and assert that `tools/list` returns all eight tools and each `tools/call`
returns valid JSON.

**Manual checks**:
1. `npx @modelcontextprotocol/inspector`, connect to `http://127.0.0.1:5123/mcp` with the bearer header, call every tool.
   **Passed for phase 3** without a token (2026-12-12, Inspector v2.19.0, Debug build, Streamable HTTP via the
   Inspector's proxy; use `127.0.0.1`, not `localhost`, because Kestrel listens on IPv4 only). **Passed for phase 4**
   with the bearer header, and refused without it (2026-12-12).
2. Open an encrypted portfolio and confirm tools work after unlock and return the "not loaded" error before.
3. Trigger **Sync Yahoo & ECB Rates** and call `get_portfolio` repeatedly during the sync; values must never be half-updated.
4. Copy the client setup for an assistant you use (for example Claude Code), then ask it: "List my open positions",
   "What did I receive in dividends in 2025, net of tax?". **Passed** (2026-12-12), together with the menu, status
   bar, and token regeneration locking out the old token.

---

## 8. Implementation phases

| Phase | Work | Done when |
|---|---|---|
| 1 | **Done.** Package and framework reference, `McpServerHost`, Host/Origin guard, `get_app_state`, started in Debug builds only | End-to-end tests pass with the SDK client (99/99); manual check with the running app still to do |
| 2 | **Done.** DTOs, `PortfolioSnapshotBuilder`, `PortfolioSnapshotService`, document activity gate, summary computation shared with the UI | Unit tests pass (78/78); UI not yet checked in the running app |
| 3 | **Done.** The remaining seven tools with filters and paging (`Tools/*.cs`, `Dtos/ToolResultDtos.cs`, `Tools/ToolArguments.cs`) | Unit tests pass (147/147), including the end-to-end SDK test calling every tool; manual Inspector check passed (2026-12-12, Inspector v2.19.0) |
| 4 | **Done.** Bearer token in `McpRequestGuard`, token and on/off preference, **File > MCP server** submenu, status bar, EN/SK strings, **Copy client setup** for seven clients (`McpAccessViewModel`, `McpClientSetup`) | Unit tests pass (190/190) and the server is off by default; manual check passed (2026-12-12): menu, status bar, Inspector with and without the bearer header, a real client, token regeneration |
| 5 | **In progress.** Integration test (done in phase 3) and manual checklist | Section 7 green: manual checks 2 (encrypted portfolio) and 3 (calls during a market sync) still to do |
| 6 | **Done.** README / AGENTS.md / architecture docs | Docs describe setup and security model |

---

## 9. Decisions needed before implementation

1. ~~Online package restore~~: done on request; `ModelContextProtocol.AspNetCore` 2.4.1 is now in the local NuGet cache.
2. **Interpretation** of "whole active portfolio" (section 1).
3. ~~Default port~~: 5123, configurable in `appconfig.json`. ~~On/off switch~~: **File > MCP server**.
4. **`resolve_ticker`**: keep it, or limit v1 to the stored mappings.
