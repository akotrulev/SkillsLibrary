# Deep-dive details — `qa-dotnet:ui-tests-appium`

Sections moved out of SKILL.md for on-demand loading. The code is in `assets/`, which builds with the analyzer set: read the file there and copy it.

## Patterns

- **Base page, [`assets/BaseAppiumPage.cs`](../assets/BaseAppiumPage.cs).** Every page extends it and goes through the inherited finders, never
  `Driver.FindElement(...)`. `WebDriverWait` and its `IgnoreExceptionTypes` come from `Selenium.Support`, so the hand-rolled predicates need no
  `DotNetSeleniumExtras`.
- **Page object, [`assets/LoginPage.cs`](../assets/LoginPage.cs).** Ids are private constants, `VerifyPageLoaded` checks the landmark, and an
  action that navigates returns the destination page. [`ScreenNamePage.cs`](../assets/ScreenNamePage.cs) is the same shape with placeholder ids;
  copy it for a new screen.
- **Component, [`assets/OrderRow.cs`](../assets/OrderRow.cs).** It keeps the row key and finds the row again on every call. The host page hands it
  out: `Row(orderNumber)` in [`OrdersPage.cs`](../assets/OrdersPage.cs).

### Sub-flow pages

Multi-step flows (onboarding, checkout) live under `AppiumTests/Pages/Onboarding/` with namespace `AppiumTests.Pages.Onboarding`. Each extends `BaseAppiumPage` and returns the next step's page object.

## Gestures — [`assets/GestureExtensions.cs`](../assets/GestureExtensions.cs)

`ScrollGesture` and `LongPress` send a driver `mobile:` command with the element's id; `Swipe` and `Tap` are W3C actions built from a
`PointerInputDevice` and an `ActionSequence`, for a gesture no driver command covers.

- A page method wraps the gesture (`SwipeToNextPhoto`), and takes the geometry from `AppiumElement.Rect`. On iOS coordinates are points, not screenshot pixels.
- `mobile: scrollGesture` takes `elementId`, `direction` and `percent`, and returns `true` while more content can scroll. Wrap a repeat of it in `BaseAppiumPage.Wait(...)` to reach an element.

## WebView

A hybrid app exposes more than one context. `BaseAppiumPage.InWebView` waits for the web context, switches, acts and always switches back in a `finally`, so a failed web step cannot leave the fixture's driver in `WEBVIEW`. A page action is:

```csharp
public void AcceptCookies() => InWebView(() => ByCss("#cookie-accept").Click());
```

- `InWebView` and `ByCss` live in the base page, so a page never calls `Driver.FindElement(By.CssSelector(...))`.
- `Driver.Contexts` is not populated at once: the WebView is created asynchronously, hence the wait.
- UiAutomator2's `mobile: getContexts` lists each WebView with its pages' titles and URLs, for an app with more than one.
