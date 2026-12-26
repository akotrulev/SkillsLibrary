# Deep-dive details — `qa-java:language-testing`

**Contents:**

- The page objects and LocalFormats
- 1. Locale-pinned UI text — assert the DOM against the catalog (idea #1)
- 3. Pseudo-localization — surface hardcoded strings and truncation (idea #3)
- 4b. Translation-key coverage — a static bundle diff (idea #4)
- ICU plurals — assert the category, per language

Sections moved out of SKILL.md for on-demand loading. Read what the task needs. Every browser class extends the suite's
`BaseTest` (`qa/java/skills/ui-test-author/playwright/assets/BaseTest.java`) and sets its locale in
`contextOptions()` from a `LocaleUnderTest` (SKILL.md § The locale under test), so each test method gets its own
context.

## The page objects and LocalFormats

One type per file in a project; they share a block here only to keep the reference short.

```java
public enum ScreenSide {
    LEFT, RIGHT
}

public final class LandingPage {
    private final Page page;
    private final Locator heading;

    public LandingPage(Page page) {
        this.page = page;
        this.heading = page.getByRole(AriaRole.HEADING, new Page.GetByRoleOptions().setLevel(1)).describe("Landing heading");
    }

    public void open() {
        page.navigate("/");
    }

    public Locator heading() {
        return heading;
    }
}

public final class AppShellPage {
    private final Page page;
    private final Locator document;
    private final Locator navigation;

    public AppShellPage(Page page) {
        this.page = page;
        this.document = page.locator("html").describe("Document root");
        this.navigation = page.getByRole(AriaRole.NAVIGATION).describe("Main navigation");
    }

    public void open() {
        page.navigate("/");
    }

    public Locator document() {
        return document;
    }

    public ScreenSide navigationSide() {
        navigation.waitFor();
        BoundingBox box = navigation.boundingBox();
        double middleOfTheScreen = page.viewportSize().width / 2.0;
        return box.x + box.width / 2 > middleOfTheScreen ? ScreenSide.RIGHT : ScreenSide.LEFT;
    }
}

public final class CheckoutPage {
    private static final Pattern ANY_TEXT = Pattern.compile("\\S");

    private final Page page;
    private final Locator anyText;
    private final Locator payButton;
    private final Locator confirmation;

    public CheckoutPage(Page page) {
        this.page = page;
        this.anyText = page.getByText(ANY_TEXT);
        this.payButton = page.getByTestId("Checkout.Pay").describe("Pay button");
        this.confirmation = page.getByTestId("Checkout.Confirmation").describe("Order confirmation");
    }

    public void open() {
        page.navigate("/checkout");
        payButton.waitFor();
    }

    public void pay() {
        payButton.click();
    }

    public Locator confirmation() {
        return confirmation;
    }

    public List<String> visibleTexts() {
        return anyText.allInnerTexts();
    }

    public boolean payLabelOverflows() {
        return (boolean) payButton.evaluate("button => button.scrollWidth > button.clientWidth + 1");
    }
}
```

`CartPage` and `OrderPage` are shaped like `LandingPage`, over `Cart.DeliveryNote` and `Order.PlacedOn`. `document` is the one CSS
locator: the `<html>` element has no role, label or test id.

```java
package i18n;

import com.ibm.icu.text.DateFormat;
import com.ibm.icu.text.NumberFormat;
import com.ibm.icu.util.Currency;
import com.ibm.icu.util.TimeZone;

import java.math.BigDecimal;
import java.time.Instant;
import java.util.Date;

public final class LocalFormats {
    private LocalFormats() {
    }

    public static String euros(BigDecimal amount, LocaleUnderTest lut) {
        NumberFormat currency = NumberFormat.getCurrencyInstance(lut.locale());
        currency.setCurrency(Currency.getInstance("EUR"));
        return currency.format(amount);
    }

    public static String longDate(Instant moment, LocaleUnderTest lut) {
        DateFormat date = DateFormat.getDateInstance(DateFormat.LONG, lut.locale());
        date.setTimeZone(TimeZone.getTimeZone(lut.timezoneId()));
        return date.format(Date.from(moment));
    }
}
```

## 1. Locale-pinned UI text — assert the DOM against the catalog (idea #1)

Pin the locale on the context (and, for a SPA that keeps its own language, tell it in `@BeforeMethod`). Then
assert the rendered text equals the bundle entry, by key: the left side is the live DOM, the right side is the
same bundle the app shipped.

```java
package i18n;

@Feature("Languages")
public class LandingI18nTest extends BaseTest {
    private static final LocaleUnderTest GERMAN = LocaleUnderTest.GERMAN;
    private LandingPage landingPage;

    @Override
    protected Browser.NewContextOptions contextOptions() {
        return GERMAN.contextOptions();
    }

    @BeforeMethod(alwaysRun = true)
    public void createPages() {
        landingPage = new LandingPage(page);
    }

    @Test(groups = {"i18n", "regression"})
    public void Should_SpeakTheVisitorsLanguage_When_TheBrowserAsksForIt() {
        landingPage.open();

        assertThat(landingPage.heading()).hasText(Catalog.t("home.title", GERMAN.locale()));
    }
}
```

A reworded string in `common_de.properties` updates the expectation automatically — the test asserts the
**wiring**, not the **words**.

### The locale matrix — one journey across every supported locale

A class that must pass in every supported locale is a TestNG `@Factory` over `Catalog.SUPPORTED`: one instance
per locale, each instance's `contextOptions()` carrying its locale. TestNG runs `@BeforeClass` once per
instance, so each locale gets its own browser on the class's one thread (`parallel="classes"` holds), and each
test its own context.

```java
@Feature("Languages")
public class CheckoutI18nTest extends BaseTest {
    private final LocaleUnderTest lut;
    private CheckoutPage checkoutPage;

    @Factory(dataProvider = "supportedLocales")
    public CheckoutI18nTest(LocaleUnderTest lut) {
        this.lut = lut;
    }

    @DataProvider
    public static Object[][] supportedLocales() {
        return Catalog.SUPPORTED.stream()
                .map(locale -> new Object[] {new LocaleUnderTest(locale, "UTC")})
                .toArray(Object[][]::new);
    }

    @Override
    protected Browser.NewContextOptions contextOptions() {
        return lut.contextOptions();
    }

    @BeforeMethod(alwaysRun = true)
    public void openCheckout() {
        checkoutPage = new CheckoutPage(page);
        checkoutPage.open();
    }

    @Test(groups = {"i18n", "critical"})
    public void Should_ConfirmPayment_When_CheckoutCompletesInTheLocale() {
        checkoutPage.pay();

        assertThat(checkoutPage.confirmation()).hasText(Catalog.t("checkout.success", lut.locale()));
    }
}
```

The pay button is found by its test id, so the same page object serves every language. The `@Factory` data provider is `static` and
sequential (no `parallel = true` with Playwright).

## 3. Pseudo-localization — surface hardcoded strings and truncation (idea #3)

Transform every source value: accent the letters, expand ~40%, wrap in sentinel brackets, leaving ICU
`{placeholders}` untouched. Load it as a real locale (`en-XA`). Then **every visible string must be wrapped** — an
unwrapped string is hardcoded and bypassed i18n.

```java
package i18n;

import java.util.List;
import java.util.Map;

public final class Pseudo {
    public static final String OPEN = "[!! ";
    public static final String CLOSE = " !!]";
    private static final Map<Character, String> ACCENTS = Map.of(
            'a', "á", 'e', "ḗ", 'i', "í", 'o', "ö", 'u', "ṵ", 'c', "ḉ", 'l', "ḷ", 'm', "ṁ", 'w', "ŵ");

    private Pseudo() {}

    public static String localize(String text) {
        StringBuilder accented = new StringBuilder();
        boolean inPlaceholder = false;
        for (char c : text.toCharArray()) {
            if (c == '{') {
                inPlaceholder = true;
            } else if (c == '}') {
                inPlaceholder = false;
            }
            accented.append(inPlaceholder ? String.valueOf(c)
                    : ACCENTS.getOrDefault(Character.toLowerCase(c), String.valueOf(c)));
        }
        long letters = accented.chars().filter(Character::isLetter).count();
        return OPEN + accented + "~".repeat((int) Math.ceil(letters * 0.4)) + CLOSE;
    }

    public static List<String> unmarked(List<String> texts) {
        return texts.stream()
                .map(String::strip)
                .filter(text -> text.length() > 1 && !text.contains(OPEN.strip()) && !text.contains(CLOSE.strip()))
                .toList();
    }
}
```

```java
@Feature("Languages")
public class PseudoI18nTest extends BaseTest {
    private CheckoutPage checkoutPage;

    @Override
    protected Browser.NewContextOptions contextOptions() {
        return LocaleUnderTest.PSEUDO.contextOptions();
    }

    @BeforeMethod(alwaysRun = true)
    public void openCheckout() {
        checkoutPage = new CheckoutPage(page);
        checkoutPage.open();
    }

    @Test(groups = {"i18n", "critical"})
    public void Should_WrapEveryVisibleString_When_LocaleIsPseudo() {
        List<String> hardcoded = Pseudo.unmarked(checkoutPage.visibleTexts());

        Assert.assertEquals(hardcoded, List.of(), "strings bypassing i18n: " + hardcoded);
    }

    @Test(groups = {"i18n", "regression"})
    public void Should_NotClipThePayLabel_When_LocaleIsPseudo() {
        boolean overflows = checkoutPage.payLabelOverflows();

        Assert.assertFalse(overflows, "the pay button cuts off its pseudo-localized label");
    }
}
```

- `localize` is the build-side transform that produces `common_en_XA.properties`; `unmarked` returns the texts that did not come from
  it.
- `visibleTexts()` and `payLabelOverflows()` are reads, made after `open()` has waited for the form. Pair the second with
  `qa-java:visual-regression` for a pixel record.
- Pseudo-loc needs **zero translators**, so it's the first i18n gate you can run — wire it into CI before any real
  locale exists.

## 4b. Translation-key coverage — a static bundle diff (idea #4)

No browser, no app — just compare the `.properties` bundles. Highest-value, cheapest, most deterministic i18n
test. Gate the build on it.

```java
package i18n;

import com.ibm.icu.text.MessageFormat;

import java.io.IOException;
import java.io.InputStream;
import java.io.InputStreamReader;
import java.nio.charset.StandardCharsets;
import java.util.List;
import java.util.Locale;
import java.util.Objects;
import java.util.Properties;
import java.util.Set;

public final class TranslationBundle {
    private final Properties source;
    private final Properties target;

    private TranslationBundle(Properties source, Properties target) {
        this.source = source;
        this.target = target;
    }

    public static TranslationBundle of(String tag) throws IOException {
        return new TranslationBundle(load("en"), load(tag));
    }

    public List<String> missingKeys() {
        return source.stringPropertyNames().stream().filter(key -> !target.containsKey(key)).sorted().toList();
    }

    public List<String> orphanKeys() {
        return target.stringPropertyNames().stream().filter(key -> !source.containsKey(key)).sorted().toList();
    }

    public List<String> emptyKeys() {
        return target.stringPropertyNames().stream().filter(key -> target.getProperty(key).isBlank()).sorted().toList();
    }

    public List<String> keysWithDriftedPlaceholders() {
        return source.stringPropertyNames().stream()
                .filter(target::containsKey)
                .filter(key -> !placeholders(source.getProperty(key)).equals(placeholders(target.getProperty(key))))
                .sorted()
                .toList();
    }

    private static Properties load(String tag) throws IOException {
        String file = "/i18n/common_" + tag + ".properties";
        Properties properties = new Properties();
        try (InputStream in = TranslationBundle.class.getResourceAsStream(file)) {
            properties.load(new InputStreamReader(Objects.requireNonNull(in, file), StandardCharsets.UTF_8));
        }
        return properties;
    }

    private static Set<String> placeholders(String value) {
        return new MessageFormat(value, Locale.ROOT).getArgumentNames();
    }
}
```

```java
package i18n;

import io.qameta.allure.Feature;
import org.testng.Assert;
import org.testng.annotations.DataProvider;
import org.testng.annotations.Test;

import java.io.IOException;
import java.util.List;

@Feature("Languages")
public class CoverageI18nTest {

    @DataProvider
    public static Object[][] targets() {
        return new Object[][] {{"de"}, {"ar"}};
    }

    @Test(dataProvider = "targets", groups = {"i18n", "critical"})
    public void Should_HaveNoMissingKeys_When_ComparedToTheSource(String tag) throws IOException {
        List<String> missing = TranslationBundle.of(tag).missingKeys();

        Assert.assertEquals(missing, List.of(), "keys missing in " + tag + ": " + missing);
    }

    @Test(dataProvider = "targets", groups = {"i18n", "critical"})
    public void Should_HaveNoEmptyValues_When_Translated(String tag) throws IOException {
        List<String> empty = TranslationBundle.of(tag).emptyKeys();

        Assert.assertEquals(empty, List.of(), "empty entries in " + tag + ": " + empty);
    }

    @Test(dataProvider = "targets", groups = {"i18n", "regression"})
    public void Should_HaveNoOrphanKeys_When_ComparedToTheSource(String tag) throws IOException {
        List<String> orphans = TranslationBundle.of(tag).orphanKeys();

        Assert.assertEquals(orphans, List.of(), "keys only " + tag + " has" + ": " + orphans);
    }

    @Test(dataProvider = "targets", groups = {"i18n", "critical"})
    public void Should_KeepPlaceholdersIdentical_When_Translated(String tag) throws IOException {
        List<String> drifted = TranslationBundle.of(tag).keysWithDriftedPlaceholders();

        Assert.assertEquals(drifted, List.of(), "placeholders changed in " + tag + ": " + drifted);
    }
}
```

The message carries the offending keys: on lists of different length TestNG prints the two sizes and nothing else. The placeholder check catches the bug a presence check misses: a translator who
renders `Welcome back, {name}` as `Bienvenue` leaves the key present but breaks interpolation. ICU names the arguments, so
`{count, plural, …}` counts as `count` however many forms the language has, and a message ICU cannot parse fails here.

## ICU plurals — assert the category, per language

English has two plural categories (one/other); Polish four; Arabic six. Load the message from the **app's catalog** — a message
written in the test proves the library, not the translation — and exercise the **boundary counts** the
language has, not just 1 and 2.

```java
package i18n;

import com.ibm.icu.text.PluralRules;

import java.util.List;
import java.util.Locale;
import java.util.Map;

public final class PluralCatalog {
    private PluralCatalog() {
    }

    public static String format(String key, Locale locale, int count) {
        return Catalog.t(key, locale, Map.of("count", count));
    }

    public static List<String> missingForms(String key, Locale locale) {
        String message = Catalog.t(key, locale);
        return PluralRules.forLocale(locale).getKeywords().stream()
                .filter(form -> !message.contains(form + " {"))
                .sorted()
                .toList();
    }
}
```

```java
package i18n;

import io.qameta.allure.Feature;
import org.testng.Assert;
import org.testng.annotations.DataProvider;
import org.testng.annotations.Test;

import java.util.List;
import java.util.Locale;

@Feature("Languages")
public class PluralI18nTest {

    @DataProvider
    public static Object[][] polishCounts() {
        return new Object[][] {{1, "1 produkt"}, {2, "2 produkty"}, {5, "5 produktów"}, {22, "22 produkty"}};
    }

    @Test(dataProvider = "polishCounts", groups = {"i18n", "regression"})
    public void Should_UseThePolishPluralForm_When_TheCountIsGiven(int count, String expected) {
        String text = PluralCatalog.format("cart.items", Locale.forLanguageTag("pl"), count);

        Assert.assertEquals(text, expected, "cart.items for " + count);
    }

    @DataProvider
    public static Object[][] languages() {
        return new Object[][] {{"en"}, {"pl"}, {"ar"}};
    }

    @Test(dataProvider = "languages", groups = {"i18n", "critical"})
    public void Should_CoverEveryPluralForm_When_TheMessageIsTranslated(String tag) {
        List<String> missingForms = PluralCatalog.missingForms("cart.items", Locale.forLanguageTag(tag));

        Assert.assertEquals(missingForms, List.of(), "plural forms cart.items lacks in " + tag + ": " + missingForms);
    }
}
```

The Polish expectations are literals from the translator's worked example, the one place this skill copies text into a test:
the count changes the words, so there is no key to compare with.
