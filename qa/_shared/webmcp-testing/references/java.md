# WebMCP — Java (Playwright 1.63, `page.evaluate`)

Playwright Java is pinned at 1.63.0: Maven Central has no 1.64 yet, and `page.webmcp()` arrives with 1.64.
Until then the suite reads and calls tools through `page.evaluate` against `document.modelContext` — the
same `getTools()` / `executeTool()` calls Playwright 1.64 makes internally. Read the SKILL.md traps first.

## 1. The launch flag

[`assets/WebMcpTest.java`](../assets/WebMcpTest.java) extends the writer's `BaseTest` and overrides its
launch hook:

```java
@Override
protected BrowserType.LaunchOptions launchOptions() {
    return new BrowserType.LaunchOptions().setArgs(List.of("--enable-features=WebMCP"));
}
```

`BaseTest` launches one browser per class in `@BeforeClass` and stamps the headless flag after this hook,
so `HEADED=1` still works and no other class gets the flag. The class sits in `com.example.uitests.tests`,
the package the writer's `testng.xml` scans, so it runs with the suite under `parallel="classes"`.

## 2. Chromium 153 and the evaluate route

1.63 bundles Chromium 153, which predates Chrome 155's change: `executeTool` wants the input as a JSON
**string**, and `getTools()` returns `inputSchema` as a string. The asset's scripts handle both, so they
keep working when a later Chromium takes objects. They are Chromium-only, like `BaseTest`; Firefox's
prototype exposes a different entry point.

The writer's rule holds — a test class calls no raw `page` method — so the scripts live in the page object,
[`assets/ProductPage.java`](../assets/ProductPage.java) (package `com.example.uitests.pages`), beside its URL
and its `Cart.Badge` locator. The test class holds tests, setup and fields only: every body is a page-object
call and its assertion.

| Member | What it does |
|---|---|
| `ProductPage.registeredTool(name, timeoutMs)` | `REGISTERED_TOOL_JS` lists this frame's tools (`tool.window === window`), re-checking on every `toolchange` event, and resolves with `{ name, inputSchema, annotations }` (a string schema parsed) once `name` is listed. When the timeout passes first it rejects with an error naming the tools that were listed, which reaches Java as a `PlaywrightException`. Returns `Map<?, ?>` |
| `ProductPage.inputSchema(name, timeoutMs)` | The `inputSchema` of that tool, as `Map<?, ?>`. Fails with the tool's name when it was registered without one |
| `ProductPage.toolNamesAfterRemoval(name, timeoutMs)` | `TOOL_NAMES_AFTER_REMOVAL_JS` resolves with this frame's tool names once `name` is gone, or with the names still listed when the timeout passes, so the test's assertion reports them. Returns `List<String>` |
| `ProductPage.callTool(name, input, timeoutMs)` | Waits for the tool to register, then `CALL_TOOL_JS`: `executeTool` with the object input, retried as a JSON string on `Failed to parse input`, raced against the timeout; returns the parsed result, as `Map<?, ?>`. A tool that navigates answers `null`, and one that answers text is no `Map`: such a tool gets a method of its own |

Registration and removal are two methods with two scripts, not one method with a `present` flag.

Why an event-driven wait: Java has no `expect.poll`, and `page.waitForFunction` does not await an async
predicate — a `Promise` is truthy, so it would return at once. `page.evaluate` itself has no timeout, so
every method carries `TIMEOUT_MS` into its script.

`page.evaluate` maps a JS object to `Map<String, Object>` and an array to `List<Object>`. The page object casts
once, and a missing value fails there with the tool's name. The test compares one entry with a literal, and the
message carries the whole map, so a failure shows what the tool did declare or answer. The cart badge uses
Playwright's web-first `assertThat(locator)`.

## 3. Annotations on this route

The evaluate route returns what the browser reports, under the spec's names, `false` unless set. **Chromium 153, the one
1.63 bundles, reports only `readOnlyHint` and `untrustedContentHint`**: a tool registered with
`consequentialHint: true` comes back without it, so checklist item D19 has no Java test yet. Chromium 159 reports
`consequentialHint` and `debugging` too (both run on 2026-12-26). From 1.64, `page.webmcp().tools()` returns
`readOnly` / `untrustedContent` / `consequential`, only when true: add the D19 test when the suite moves.

## 4. Errors

An `executeTool` failure reaches Java as a `PlaywrightException` carrying the DOMException name; the
page's own message does not cross, and a throwing `execute` gives only an `OperationError`. Error-path
tests assert an `isError` result (checklist C13). A throw that the test expects is asserted with
`Assert.expectThrows(PlaywrightException.class, …)`, never caught.

## 5. Frames

The scripts filter `tool.window === window`, so they report the frame they run in. For a child frame, find
it in `page.frames()` and give that frame's page object the same script through `frame.evaluate(…)`; the
iframe needs `allow="tools"`.

## 6. Running it

- The tests need `BASE_URL` and an app that registers the tools; they belong to group `webmcp`, so a run
  against an environment without WebMCP excludes them with `excludeGroups("webmcp")` in the Gradle
  `useTestNG` block.
- Failure evidence comes from `BaseTest` like any other test: `build/playwright-artifacts/WebMcpTest.<method>.{png,zip,webm}`.
- Observing the page's own agent through the CDP `WebMCP` domain is documented in the TypeScript
  reference; whether the bundled Chromium 153 serves that experimental domain is not established, so no
  Java gate is built on it until 1.64.

## 7. From 1.64

When `com.microsoft.playwright:playwright` 1.64 is on Maven Central (plan 003 §2.5): from 1.64,
`page.webmcp().tools(new WebMCP.ToolsOptions().setTimeout(10_000))` and
`page.webmcp().callTool("add_to_cart", Map.of("sku", "sku-123", "quantity", 2), new WebMCP.CallToolOptions().setTimeout(10_000))`
replace `CALL_TOOL_JS` and the listing half of the two wait scripts inside `ProductPage`; `frame.webmcp()`
covers child frames.
Keep the event-driven wait for registration and removal — Java still has no polling assertion — and add
the D19 test on the normalized `consequential` key (§3).
