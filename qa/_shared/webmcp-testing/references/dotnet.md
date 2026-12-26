# WebMCP — .NET (Microsoft.Playwright 1.63, `Page.EvaluateAsync`)

Microsoft.Playwright is pinned at 1.63.0: NuGet has no 1.64 yet, and `Page.Webmcp` arrives with 1.64.
Until then the suite reads and calls tools through `Page.EvaluateAsync` against `document.modelContext` —
the same `getTools()` / `executeTool()` calls Playwright 1.64 makes internally. Read the SKILL.md traps
first.

## 1. The launch flag lives in a runsettings, and the suite runs on its own

`PageTest` launches the browser **once per worker** and every later fixture on that worker reuses it,
whatever it overrides (plan 003 D32). A per-class `LaunchOptionsAsync()` override is therefore unreliable,
and the flag goes in a settings file instead:
[`assets/webmcp.runsettings`](../assets/webmcp.runsettings) repeats the writer's `ui.runsettings` keys
(`BrowserName`, `ExpectTimeout`, `TestIdAttribute`, `LaunchOptions/Headless`) and adds:

```xml
<LaunchOptions>
  <Headless>true</Headless>
  <Args>['--enable-features=WebMCP']</Args>
</LaunchOptions>
```

The adapter parses `Args` as a JSON array. Copy the file beside `ui.runsettings`, and
[`assets/WebMcpTests.cs`](../assets/WebMcpTests.cs) and [`assets/ProductPage.cs`](../assets/ProductPage.cs)
into the test project. The fixture is
`[Category("webmcp")]`, which splits the project into two runs:

| Run | Command |
|---|---|
| The WebMCP suite | `dotnet test --settings webmcp.runsettings --filter TestCategory=webmcp` |
| Everything else | `dotnet test --filter TestCategory!=webmcp` |

`--settings` replaces the csproj's `RunSettingsFilePath` for that run only. The main run — locally and in
every CI job — must carry `TestCategory!=webmcp` once the fixture exists; without the flag
`document.modelContext` is undefined and the WebMCP tests fail. The root-namespace `AuthSetup` signs in
before this fixture too, so the WebMCP run needs `E2E_USER` and `E2E_PASSWORD` as well as `BASE_URL`.

## 2. Chromium 153 and the evaluate route

1.63 bundles Chromium 153, which predates Chrome 155's change: `executeTool` wants the input as a JSON
**string**, and `getTools()` returns `inputSchema` as a string. The asset's scripts handle both. They are
Chromium-only, like the runsettings; Firefox's prototype exposes a different entry point.

The writer's rule holds — a test class calls no raw `Page` method — so the scripts live in the page object,
`ProductPage` (namespace `Example.UiTests.Pages`), beside its URL and its `CartBadge` locator. The test
class holds tests, setup and fields only: every body is a page-object call and its assertion.

| Member | What it does |
|---|---|
| `ProductPage.RegisteredToolAsync(name, timeoutMs)` | `RegisteredToolJs` lists this frame's tools (`tool.window === window`), re-checking on every `toolchange` event, and resolves with `{ name, inputSchema, annotations }` (a string schema parsed) once `name` is listed. When the timeout passes first it rejects with an error naming the tools that were listed, which reaches .NET as a `PlaywrightException` |
| `ProductPage.ToolNamesAfterRemovalAsync(name, timeoutMs)` | `ToolNamesAfterRemovalJs` resolves with this frame's tool names once `name` is gone, or with the names still listed when the timeout passes, so the test's assertion reports them |
| `ProductPage.CallToolAsync(name, input, timeoutMs)` | Waits for the tool to register, then `CallToolJs`: `executeTool` with the object input, retried as a JSON string on `Failed to parse input`, raced against the timeout; returns the parsed result |

Registration and removal are two methods with two scripts, not one method with a `present` flag.

Why an event-driven wait: .NET Playwright has no `expect.poll`, and `WaitForFunctionAsync` does not await
an async predicate — a `Promise` is truthy, so it would return at once. `EvaluateAsync` itself has no
timeout, so every method carries `TimeoutMs` into its script. The anonymous argument objects keep their
lower-case property names (`name`, `input`, `timeout`), which is what the scripts destructure.

## 3. Annotations on this route

The evaluate route returns what the browser reports, under the spec's names, `false` unless set. **Chromium 153, the one
1.63 bundles, reports only `readOnlyHint` and `untrustedContentHint`**: a tool registered with
`consequentialHint: true` comes back without it, so checklist item D19 has no .NET test yet. Chromium 159 reports
`consequentialHint` and `debugging` too (both run on 2026-12-26). From 1.64, `Page.Webmcp.ToolsAsync()` returns
`readOnly` / `untrustedContent` / `consequential`, only when true: add the D19 test when the suite moves.

## 4. Errors

An `executeTool` failure reaches .NET as a `PlaywrightException` carrying the DOMException name; the
page's own message does not cross, and a throwing `execute` gives only an `OperationError`. Error-path
tests assert an `isError` result (checklist C13). A throw that the test expects is asserted with
`Assert.ThrowsAsync<PlaywrightException>(…)`, never caught.

## 5. Frames

The scripts filter `tool.window === window`, so they report the frame they run in. For a child frame, find
it in `Page.Frames` and give that frame's page object the same script through `frame.EvaluateAsync(…)`; the
iframe needs `allow="tools"`.

## 6. Evidence

`BaseTest` keeps the failure evidence like any other test:
`<WorkDirectory>/playwright-artifacts/WebMcpTests.<Test>.{zip,png,webm}`, attached to the TRX and Allure.
Observing the page's own agent through the CDP `WebMCP` domain is documented in the TypeScript reference;
whether the bundled Chromium 153 serves that experimental domain is not established, so no .NET gate is
built on it until 1.64.

## 7. From 1.64

When `Microsoft.Playwright.NUnit` 1.64 is on NuGet (plan 003 §2.5): from 1.64,
`await Page.Webmcp.ToolsAsync(new() { Timeout = 10_000 })` and
`await Page.Webmcp.CallToolAsync("add_to_cart", new Dictionary<string, object> { ["sku"] = "sku-123", ["quantity"] = 2 }, new() { Timeout = 10_000 })`
replace `CallToolJs` and the listing half of the two wait scripts inside `ProductPage`; `Frame.Webmcp` covers
child frames. The
launch flag still lives in `webmcp.runsettings` and the suite keeps its own run. Keep the event-driven wait
for registration and removal, and add the D19 test on the normalized `consequential` key (§3).
