# MCP Integration Plan — StockMonitor (HTTP transport)

> **Goal**: let Claude (Claude Code, or the Claude desktop app through a bridge) read the portfolio that is
> currently open in StockMonitor while the app is running, through an MCP server embedded in the WPF process
> and served over local Streamable HTTP.
>
> **Status**: branch `v2/mcp-server`. Done: NuGet package + ASP.NET Core framework reference, `appconfig.json`
> with configurable port, `McpServerOptions` registered in DI (section 2a). Not started: host, tools, security, UI.
> Version 1 is **read-only**.

---

## 1. Scope

### Tools (MCP "endpoints") in version 1

| # | Tool | What it returns | Source in the app |
|---|---|---|---|
| 0 | `get_app_state` | Opened file, encrypted/dirty flags, account number, report date, base currency, last market sync, counts, busy flag | `MainViewModel` (`StorageFilePath`, `IsEncrypted`, `IsDirty`, `AccountNumber`, `ReportDateUtc`, `SelectedBaseCurrency`, `IsBusy`) + `PortfolioDocument.Settings.LastMarketSyncUtc` |
| 1 | `get_portfolio` | The whole active portfolio: summary totals, allocations, and every lot (open and closed) | `PortfolioDocument.Lots` after `RecalculateAll`, summary from `ComputeSummarySnapshot` |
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
         ├─ McpAuthMiddleware      bearer token + Host/Origin checks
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
| `McpServerHost.cs` | Owns the `WebApplication` lifetime: `StartAsync`, `StopAsync`, port binding, error reporting (port in use). Registers bridge singletons resolved from `App.Services`. |
| `McpServerOptions.cs` | **Done.** `Port` from `appconfig.json` (default `5123`). The on/off switch and token are user state, so they are persisted by `AppPreferencesService`, not in `appconfig.json`. |
| `McpAuthMiddleware.cs` | Rejects requests without `Authorization: Bearer <token>` (constant-time compare), with a non-local `Host`, or with an `Origin` header that is not `null`/localhost (DNS-rebinding protection). |
| `PortfolioSnapshotService.cs` | Produces a consistent snapshot: marshals to the WPF Dispatcher, waits for any in-flight recalculation, calls the builder, returns immutable DTOs. |
| `PortfolioSnapshotBuilder.cs` | Pure functions: `PortfolioDocument` + view-model state → DTO records. No WPF dependency, so it is testable directly. |
| `Dtos/*.cs` | `sealed record` DTOs: `AppStateDto`, `PortfolioDto`, `PortfolioSummaryDto`, `LotDto`, `CashOperationDto`, `TaxRuleDto`, `TickerMappingDto`, `ResolvedTickerDto`, `HistoryPointDto`, `DividendDto`, `DividendYearTotalDto`, `ListResult<T>`. |
| `Tools/AppStateTools.cs` | `get_app_state` |
| `Tools/PortfolioTools.cs` | `get_portfolio`, `get_portfolio_history` |
| `Tools/CashTools.cs` | `list_cash_operations` |
| `Tools/DividendTools.cs` | `list_dividends` |
| `Tools/ReferenceDataTools.cs` | `list_tax_rules`, `list_ticker_mappings`, `resolve_ticker` |

### Modified files

| File | Change |
|---|---|
| `StockMonitor/StockMonitor.csproj` | **Done.** `<FrameworkReference Include="Microsoft.AspNetCore.App" />`, `<PackageReference Include="ModelContextProtocol.AspNetCore" Version="2.4.1" />`, `appconfig.json` copied to output. |
| `StockMonitor/App.xaml.cs` | **Partly done** (configuration and options registered). Still to do: register `PortfolioSnapshotService` and `McpServerHost`; start the host after `MainWindow.Show()` when enabled; add `OnExit` that stops it (bounded wait, e.g. 2 s). |
| `StockMonitor/ViewModels/MainViewModel.cs` | Add a recalculation gate (see section 3), an `internal` read accessor for the current document and state used only by the snapshot service, and the MCP on/off command plus status text. |
| `StockMonitor/Services/AppPreferencesService.cs` | Persist `McpEnabled`, `McpPort`, `McpToken` in `AppPreferences`. |
| `StockMonitor/MainWindow.xaml` | File menu: **Claude access (MCP)** toggle and **Copy Claude Code command**. Status bar: "MCP: 127.0.0.1:5123" indicator when running. |
| `StockMonitor/Resources/Strings.resx`, `Strings.sk.resx` | EN and SK strings for the new menu items, status text and errors. |
| `README.md`, `AGENTS.md`, `docs/ARCHITECTURE_AND_HANDOFF.md` | New "Claude / MCP access" section and solution-map entries. |
| `StockMonitor.Tests/*` | New tests (section 7). |

---

## 3. Data consistency and threading

**Why this needs care.** `RecalculateAndRefreshAsync` runs `PortfolioCalculationService.RecalculateAll(_document)`
inside `Task.Run`, so it mutates the same `PositionLot` instances on a thread-pool thread, while UI edits mutate
them on the UI thread. MCP requests arrive on Kestrel threads. Reading `_document` directly from a tool could
return half-recalculated values.

**Rules:**

1. **Never return model objects.** Tools return DTO records copied from the models. The models are
   `ObservableObject`s with `[JsonIgnore]` UI properties, and they keep changing after the call returns.
2. **Copy on the UI thread, outside a recalculation.**
   - Add `private readonly SemaphoreSlim _recalcGate = new(1, 1);` to `MainViewModel`. `RecalculateAndRefreshAsync`
     holds it from before `Task.Run` until the new collections have been assigned.
   - `PortfolioSnapshotService.GetAsync()` does `Dispatcher.InvokeAsync(async () => { await gate.WaitAsync(timeout); try { return builder.Build(...); } finally { gate.Release(); } }).Task.Unwrap()`.
   - Timeout of about 10 s. If it expires, the tool returns an MCP error ("StockMonitor is recalculating, try again").
3. **Not loaded yet.** While `MainViewModel` is still initializing (`_isInitializing`), or no document is loaded,
   tools return an error result with a clear message instead of an empty portfolio.
4. **Encrypted files.** Tools read only the in-memory, already-decrypted document. The password and the
   `DocumentEncryptionKey` never leave `MainViewModel`.
5. **Cost.** Snapshots are built per request (hundreds of lots, cheap). A version-counter cache can be added later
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

### 0. `get_app_state()`
`{ file, isEncrypted, isDirty, accountNumber, reportDateUtc, baseCurrency, lastMarketSyncUtc, openLots, closedLots, tickers, cashOperations, dividends, isBusy, statusMessage, appVersion }`

### 1. `get_portfolio(status = "all" | "open" | "closed", ticker?, includeLots = true, limit, offset)`
- `summary`: `openLotsCount, closedLotsCount, distinctInstrumentsCount, openInvestedBase, openMarketValueBase,
  openCapitalProfitBase, closedRealizedProfitBase, totalCapitalProfitBase, totalGrossDividendsBase,
  totalWithholdingTaxBase, totalNetDividendsBase, totalFreeFundsInterestBase, totalDepositsBase,
  totalOverallProfitBase, totalOverallReturnPercent` (the existing `SummarySnapshot` fields; the computation is
  extracted from `ComputeSummarySnapshot` so the UI and MCP share one code path).
- `allocationByInstrument`, `allocationByCountry`: `{ label, valueBase, sharePercent }`.
- `lots[]` (`LotDto`): `id, externalPositionId, ticker, companyName, yahooSymbol, category, countryCode,
  stockCurrency, status, tradeType, quantity, openDate, closeDate, openPrice, closeOrCurrentPrice,
  currentMarketPrice, openCost, openCostBase, closeOrCurrentValue, closeOrCurrentValueBase, capitalProfitLoss,
  capitalProfitLossBase, capitalReturnPercent, grossDividends, withholdingTax, netDividends, netDividendsBase,
  spinoffProceedsBase, totalProfitBase, totalReturnPercent, effectiveDividendTaxRate, openCommission,
  closeCommission, swap, rollover, stopLoss, takeProfit, isOpenPriceManual, isClosePriceManual, comment, source`.
- Excluded: sparkline points, UI-only properties, merged position IDs.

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

```csharp
// McpServerHost.StartAsync (sketch)
WebApplicationBuilder builder = WebApplication.CreateSlimBuilder();
builder.WebHost.UseUrls($"http://127.0.0.1:{options.Port}");
builder.Services.AddSingleton(App.Services.GetRequiredService<PortfolioSnapshotService>());
builder.Services
    .AddMcpServer(o => o.ServerInfo = new() { Name = "StockMonitor", Version = appVersion })
    .WithHttpTransport(o => o.Stateless = true)
    .WithTools<AppStateTools>()
    .WithTools<PortfolioTools>()
    .WithTools<CashTools>()
    .WithTools<DividendTools>()
    .WithTools<ReferenceDataTools>();

_app = builder.Build();
_app.UseMiddleware<McpAuthMiddleware>();
_app.MapMcp("/mcp");
await _app.StartAsync(ct);
```

- **Loopback only**: bind `127.0.0.1`, never `0.0.0.0` or `*`.
- **Token**: 32 random bytes (`RandomNumberGenerator`), Base64Url, generated when access is first enabled and
  stored in the app preferences under `%LocalAppData%\StockMonitor\`. A **Regenerate token** action is available.
  The token is never logged.
- **Host/Origin checks**: `Host` must be `127.0.0.1:{port}` or `localhost:{port}`. A browser `Origin` that is not
  localhost is rejected with 403.
- **Off by default**. Enabling it is an explicit File-menu action and persists across restarts.
- **Failure handling**: if the port is in use, show a localized status-bar message and keep the app running.
  No unhandled exception reaches `DispatcherUnhandledException`.
- **Logging**: Kestrel and MCP logs go to `%LocalAppData%\StockMonitor\mcp.log` (warning level and up), never to stdout.
- **Privacy**: whatever a tool returns is sent to Claude. The File-menu item shows a one-time explanation when access is enabled.

---

## 6. Connecting Claude

Claude Code (the app's **Copy Claude Code command** fills in port and token):

```powershell
claude mcp add --transport http stockmonitor http://127.0.0.1:5123/mcp --header "Authorization: Bearer <token>"
```

Claude desktop app (`claude_desktop_config.json`, requires Node.js):

```json
{
  "mcpServers": {
    "stockmonitor": {
      "command": "npx",
      "args": ["mcp-remote", "http://127.0.0.1:5123/mcp", "--header", "Authorization: Bearer ${STOCKMONITOR_MCP_TOKEN}"],
      "env": { "STOCKMONITOR_MCP_TOKEN": "<token>" }
    }
  }
}
```

---

## 7. Testing

**Unit tests** (`StockMonitor.Tests`, which already references the WPF project and has `InternalsVisibleTo`):
- `PortfolioSnapshotBuilderTests`: map a seeded `PortfolioDocument` (existing XTB seed/test helpers) and assert
  DTO fields, base-currency labelling, status/ticker filters, paging, and history downsampling.
- `McpAuthMiddlewareTests`: missing token → 401, wrong token → 401, foreign `Origin` → 403, foreign `Host` → 403, valid → pass.
- `ListResult` paging edge cases: offset past the end, limit clamped to the maximum.

**Integration test**: start `McpServerHost` on a free port with a fake snapshot source, connect with the SDK's
HTTP client transport (`ModelContextProtocol` client, already a transitive dependency), and assert that
`tools/list` returns all eight tools and each `tools/call` returns valid JSON.

**Manual checks**:
1. `npx @modelcontextprotocol/inspector`, connect to `http://127.0.0.1:5123/mcp` with the bearer header, call every tool.
2. Open an encrypted portfolio and confirm tools work after unlock and return the "not loaded" error before.
3. Trigger **Sync Yahoo & ECB Rates** and call `get_portfolio` repeatedly during the sync; values must never be half-updated.
4. `claude mcp add ...`, then ask Claude: "List my open positions", "What did I receive in dividends in 2025, net of tax?".

---

## 8. Implementation phases

| Phase | Work | Done when |
|---|---|---|
| 1 | Package and framework reference, `McpServerHost`, `get_app_state` only, started unconditionally in Debug builds | MCP Inspector lists and calls `get_app_state` |
| 2 | DTOs, `PortfolioSnapshotBuilder`, `PortfolioSnapshotService`, recalculation gate, summary computation shared with the UI | Builder unit tests pass and the UI summary is unchanged |
| 3 | The remaining seven tools with filters and paging | All tools callable from Inspector with sensible output |
| 4 | Auth middleware, token, preferences, File-menu toggle, status bar, EN/SK strings, copy-command action | Security tests pass and access is off by default |
| 5 | Integration test and manual checklist | Section 7 green |
| 6 | README / AGENTS.md / architecture docs | Docs describe setup and security model |

---

## 9. Decisions needed before implementation

1. ~~Online package restore~~: done on request; `ModelContextProtocol.AspNetCore` 2.4.1 is now in the local NuGet cache.
2. **Interpretation** of "whole active portfolio" (section 1).
3. ~~Default port~~: 5123, configurable in `appconfig.json`. Still open: location of the on/off switch (File menu).
4. **`resolve_ticker`**: keep it, or limit v1 to the stored mappings.
