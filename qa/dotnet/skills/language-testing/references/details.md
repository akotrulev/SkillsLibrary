# Deep-dive details — `qa-dotnet:language-testing`

**Contents:**

- 0. Page objects
- 3. Pseudo-localization — surface hardcoded strings and truncation (idea #3)
- 4b. Translation-key coverage — a static resource diff (idea #4)
- ICU plurals & gender — assert the category, per language
- Locale matrix — one journey across every supported culture
- Examples

Sections moved out of SKILL.md for on-demand loading. Read what the task needs. Every browser fixture here
derives from `LocalizedTest` (SKILL.md §1), which takes the culture as a fixture parameter.

## 0. Page objects

One type per file in a project; they share a block here only to keep the reference short. Each owns its URL,
builds its locators once and asserts nothing.

```csharp
using System.Text.RegularExpressions;
using Microsoft.Playwright;

namespace Example.UiTests.Pages;

public enum ScreenSide
{
    Left,
    Right,
}

public sealed class LandingPage(IPage page)
{
    public ILocator Heading { get; } = page.GetByRole(AriaRole.Heading, new() { Level = 1 }).Describe("Landing heading");

    public async Task OpenAsync() => await page.GotoAsync("/");
}

public sealed class CartPage(IPage page)
{
    public ILocator DeliveryNote { get; } = page.GetByTestId("Cart.DeliveryNote").Describe("Cart delivery note");

    public async Task OpenAsync() => await page.GotoAsync("/cart");
}

public sealed class OrderPage(IPage page)
{
    public ILocator PlacedOn { get; } = page.GetByTestId("Order.PlacedOn").Describe("Order placed-on date");

    public async Task OpenAsync(string orderId) => await page.GotoAsync($"/orders/{orderId}");
}

public sealed class AppShellPage(IPage page)
{
    public ILocator Document { get; } = page.Locator("html").Describe("Document root");

    public ILocator Navigation { get; } = page.GetByRole(AriaRole.Navigation).Describe("Main navigation");

    public async Task OpenAsync() => await page.GotoAsync("/");

    public async Task<ScreenSide> NavigationSideAsync()
    {
        await Navigation.WaitForAsync();
        LocatorBoundingBoxResult box = await Navigation.BoundingBoxAsync()
            ?? throw new InvalidOperationException("The main navigation has no bounding box");
        int viewportWidth = page.ViewportSize?.Width
            ?? throw new InvalidOperationException("The context has no fixed viewport");
        return box.X + box.Width / 2 > viewportWidth / 2f ? ScreenSide.Right : ScreenSide.Left;
    }
}

public sealed class CheckoutPage(IPage page)
{
    private readonly ILocator _anyText = page.GetByText(new Regex(@"\S"));
    private readonly ILocator _pay = page.GetByTestId("Checkout.Pay").Describe("Pay button");

    public ILocator Confirmation { get; } = page.GetByTestId("Checkout.Confirmation").Describe("Order confirmation");

    public async Task OpenAsync()
    {
        await page.GotoAsync("/checkout");
        await _pay.WaitForAsync();
    }

    public async Task PayAsync() => await _pay.ClickAsync();

    public Task<IReadOnlyList<string>> VisibleTextsAsync() => _anyText.AllInnerTextsAsync();

    public Task<bool> PayLabelOverflowsAsync() => _pay.EvaluateAsync<bool>("el => el.scrollWidth > el.clientWidth + 1");
}
```

- `Document` is the one CSS locator: the `<html>` element has no role, label or test id.
- `NavigationSideAsync()` measures **after** a wait for the navigation, and reads the context's viewport
  (`BaseTest` contexts have the runsettings default; a fixture that sets `ViewportSize` changes it).
- `VisibleTextsAsync()` and `PayLabelOverflowsAsync()` are reads, called after `OpenAsync()` has waited for the
  page.

## 3. Pseudo-localization — surface hardcoded strings and truncation (idea #3)

Transform every source value: accent the letters, expand ~40%, wrap in sentinel brackets. Load it as a real
culture (`qps-ploc`). Then **every visible string must be wrapped** — an unwrapped string is hardcoded and bypassed
i18n.

```csharp
using System.Text;

namespace Example.UiTests.Support;

public static class Pseudo
{
    public const string Open = "[!! ";
    public const string Close = " !!]";

    private static readonly Dictionary<char, string> Accents = new()
    {
        ['a'] = "á", ['e'] = "ḗ", ['i'] = "í", ['o'] = "ö", ['u'] = "ṵ",
        ['c'] = "ḉ", ['l'] = "ḷ", ['m'] = "ṁ", ['w'] = "ŵ",
    };

    public static string Localize(string text)
    {
        StringBuilder accented = new();
        bool insidePlaceholder = false;
        foreach (char character in text)
        {
            insidePlaceholder = character == '{' || (insidePlaceholder && character != '}');
            accented.Append(insidePlaceholder ? character.ToString() : Accents.GetValueOrDefault(char.ToLowerInvariant(character), character.ToString()));
        }
        string padding = new('~', (int)Math.Ceiling(accented.ToString().Count(char.IsLetter) * 0.4));
        return $"{Open}{accented}{padding}{Close}";
    }

    public static IReadOnlyList<string> Unmarked(IEnumerable<string> texts) =>
        [.. texts.Select(text => text.Trim()).Where(text => text.Length > 1 && !text.Contains(Open.Trim()) && !text.Contains(Close.Trim()))];
}
```

Use `qps-ploc`, the pseudo culture the .NET SDK knows: it builds and copies `Common.qps-ploc.resx` like any other
language. A `Common.en-XA.resx` compiles into the main assembly instead, and the app silently serves the fallback language.
Add `qps-ploc` to the app's supported cultures in the test environments.

`Localize` is the build-side transform that produces the `qps-ploc` resources; it leaves `{0}` placeholders
untouched. `Unmarked` returns the texts that did not come from it, hardcoded and bypassing i18n.

```csharp
using Example.UiTests.Pages;
using Example.UiTests.Support;
using NUnit.Framework;

namespace Example.UiTests.Tests;

[TestFixture("qps-ploc", "UTC")]
public sealed class PseudoI18nTests(string locale, string timezoneId) : LocalizedTest(locale, timezoneId)
{
    private CheckoutPage _checkout = null!;

    [SetUp]
    public async Task OpenCheckout()
    {
        _checkout = new CheckoutPage(Page);
        await _checkout.OpenAsync();
    }

    [Test]
    public async Task Should_WrapEveryVisibleString_When_RenderedInThePseudoLocale()
    {
        IReadOnlyList<string> hardcoded = Pseudo.Unmarked(await _checkout.VisibleTextsAsync());

        Assert.That(hardcoded, Is.Empty, "strings bypassing i18n");
    }

    [Test]
    public async Task Should_FitThePayLabel_When_TheTextExpands()
    {
        bool overflows = await _checkout.PayLabelOverflowsAsync();

        Assert.That(overflows, Is.False, "the pay button cuts off its pseudo-localized label");
    }
}
```

Pseudo-loc needs **zero translators**, so it is the first i18n gate to wire into CI. Pair the overflow check
with `qa-dotnet:visual-regression` for a pixel record.

## 4b. Translation-key coverage — a static resource diff (idea #4)

No browser, no app — compare the resource sets. `GetResourceSet(culture, createIfNotExists: true,
tryParents: false)` returns **only** that culture's keys, so a missing key shows up instead of resolving from the
invariant set. Gate the build on it.

```csharp
using Example.UiTests.Support;
using NUnit.Framework;

namespace Example.UiTests.Tests;

[TestFixture("de")]
[TestFixture("ar")]
public sealed class CoverageI18nTests(string culture)
{
    [Test]
    public void Should_HaveNoMissingKeys_When_ComparedToTheSource() =>
        Assert.That(ResxCatalog.MissingKeys(culture), Is.Empty, $"keys missing in {culture}");

    [Test]
    public void Should_HaveNoEmptyValues_When_Translated() =>
        Assert.That(ResxCatalog.EmptyKeys(culture), Is.Empty, $"empty entries in {culture}");

    [Test]
    public void Should_HaveNoOrphanKeys_When_ComparedToTheSource() =>
        Assert.That(ResxCatalog.OrphanKeys(culture), Is.Empty, $"keys only {culture} has");

    [Test]
    public void Should_KeepPlaceholdersIdentical_When_Translated() =>
        Assert.That(ResxCatalog.KeysWithDriftedPlaceholders(culture), Is.Empty, $"placeholders changed in {culture}");
}
```

```csharp
using System.Collections;
using System.Globalization;
using System.Resources;
using System.Text.RegularExpressions;

namespace Example.UiTests.Support;

public static class ResxCatalog
{
    private const string SourceCulture = "en";
    private static readonly ResourceManager Resources = new("MyApp.Resources.Common", typeof(MyApp.Marker).Assembly);
    private static readonly Regex Placeholder = new(@"\{\d+}");

    public static IReadOnlyList<string> MissingKeys(string culture) => [.. Entries(SourceCulture).Keys.Except(Entries(culture).Keys).Order()];

    public static IReadOnlyList<string> OrphanKeys(string culture) => [.. Entries(culture).Keys.Except(Entries(SourceCulture).Keys).Order()];

    public static IReadOnlyList<string> EmptyKeys(string culture) =>
        [.. Entries(culture).Where(entry => string.IsNullOrWhiteSpace(entry.Value)).Select(entry => entry.Key).Order()];

    public static IReadOnlyList<string> KeysWithDriftedPlaceholders(string culture)
    {
        Dictionary<string, string> source = Entries(SourceCulture);
        return [.. Entries(culture)
            .Where(entry => source.ContainsKey(entry.Key) && !Placeholders(entry.Value).SequenceEqual(Placeholders(source[entry.Key])))
            .Select(entry => entry.Key)
            .Order()];
    }

    private static Dictionary<string, string> Entries(string culture)
    {
        CultureInfo info = culture == SourceCulture ? CultureInfo.InvariantCulture : CultureInfo.GetCultureInfo(culture);
        ResourceSet set = Resources.GetResourceSet(info, createIfNotExists: true, tryParents: false)
            ?? throw new InvalidOperationException($"No resource set for '{culture}'");
        return set.Cast<DictionaryEntry>().ToDictionary(entry => (string)entry.Key, entry => (string?)entry.Value ?? string.Empty);
    }

    private static IEnumerable<string> Placeholders(string text) => Placeholder.Matches(text).Select(match => match.Value).Order();
}
```

The placeholder check catches what a presence check misses: a translator who renders `Welcome back, {0}` as
`Bienvenue` (dropping `{0}`) leaves the key present but breaks interpolation.

## ICU plurals & gender — assert the category, per language

The BCL has no CLDR plural rules. English has two categories (one/other), Polish four, Arabic six. Load the message from the
**app's catalog** — a message written in the test proves the library, not the translation — and exercise the **boundary
counts** the language has, not just 1 and 2.

- Format with the library the application formats with; below that is the `MessageFormat` package, which carries the CLDR
  plural rules. ICU4N (the .NET port of ICU4J) keeps its own `MessageFormat` class internal.
- **ICU4N**'s `PluralRules` names the categories of a language. NuGet has prereleases of it only, so pin the exact version.

```csharp
using System.Globalization;
using Example.UiTests.Support;
using NUnit.Framework;

namespace Example.UiTests.Tests;

public sealed class PluralI18nTests
{
    [TestCase(1, "1 produkt")]
    [TestCase(2, "2 produkty")]
    [TestCase(5, "5 produktów")]
    [TestCase(22, "22 produkty")]
    public void Should_UseThePolishPluralForm_When_TheCountIsGiven(int count, string expected)
    {
        string text = PluralCatalog.Format("cart.items", CultureInfo.GetCultureInfo("pl"), count);

        Assert.That(text, Is.EqualTo(expected), $"cart.items for {count}");
    }

    [TestCase("en")]
    [TestCase("pl")]
    [TestCase("ar")]
    public void Should_CoverEveryPluralForm_When_TheMessageIsTranslated(string culture)
    {
        IReadOnlyList<string> missingForms = PluralCatalog.MissingForms("cart.items", CultureInfo.GetCultureInfo(culture));

        Assert.That(missingForms, Is.Empty, $"plural forms cart.items lacks in {culture}");
    }
}
```

```csharp
using System.Globalization;
using ICU4N.Text;
using Jeffijoe.MessageFormat;

namespace Example.UiTests.Support;

public static class PluralCatalog
{
    public static string Format(string key, CultureInfo culture, int count) =>
        new MessageFormatter(useCache: false)
            .FormatMessage(Catalog.T(key, culture), new Dictionary<string, object?> { ["count"] = count }, culture);

    public static IReadOnlyList<string> MissingForms(string key, CultureInfo culture)
    {
        string message = Catalog.T(key, culture);
        return [.. PluralRules.GetInstance(culture).Keywords.Where(form => !message.Contains($"{form} {{"))];
    }
}
```

The Polish expectations are literals from the translator's worked example, the one place this skill copies text into a test:
the count changes the words, so there is no key to compare with.

## Locale matrix — one journey across every supported culture

`qa-dotnet:data-driven-testing`'s row binding applied to cultures: the fixture is the row, so each culture gets
its own context with its own `Locale` and `TimezoneId`, and the rows run as parallel fixtures.

```csharp
[TestFixtureSource(typeof(SupportedLocales), nameof(SupportedLocales.All))]
public sealed class CheckoutI18nTests(string locale, string timezoneId) : LocalizedTest(locale, timezoneId)
{
    [Test]
    public async Task Should_ConfirmTheOrder_When_CheckingOutInTheCulture()
    {
        CheckoutPage checkout = new(Page);
        await checkout.OpenAsync();

        await checkout.PayAsync();

        await Expect(checkout.Confirmation, "order confirmation").ToHaveTextAsync(Catalog.T("checkout.success", Culture));
    }
}
```

The old shape — a `[TestCaseSource]` of culture names with `Browser.NewContextAsync(new() { Locale = name })`
inside the test — opened a second context the test had to close, skipped `BaseTest`'s evidence and drove a raw
page. The fixture row replaces all of it.

## Examples

**A reword is a non-event.** Marketing changes the German CTA from „Jetzt kaufen" to „Sofort bestellen". A
literal suite turns red across every German test; this suite re-reads `Common.de.resx` through
`Catalog.T("home.cta", culture)` and stays green — it asserts the button is wired to `home.cta`, which is still
true.

**Pseudo-loc catches what nothing else does.** A developer hardcodes a "Loading…" spinner label in a Razor
component. The culture-pinned tests pass (the resources are complete), the coverage diff passes (there is no key
at all), but `Should_WrapEveryVisibleString_When_RenderedInThePseudoLocale` lists "Loading…" without brackets.
