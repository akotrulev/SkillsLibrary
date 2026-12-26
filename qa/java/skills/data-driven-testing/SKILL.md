---
name: data-driven-testing
description: Use when one Java/TestNG test must run over many rows from an external CSV, JSON or spreadsheet. Triggers "run this test for every row". Not for building test objects (test-data-builder).
disable-model-invocation: true
---

# Data-Driven Testing (Java 21 / TestNG) — **canonical stack**

This is the **canonical** stack of the `qa/java/skills/data-driven-testing/` family: TestNG's `@DataProvider` is the archetypal data-driven mechanism. The `dotnet` (NUnit `[TestCaseSource]`) and `typescript` (Vitest `test.for`) siblings are ported from this file; only the runner API and the parsing library change.

## What "data-driven" means (and what it does not)

A **data-driven test** is **one test body** exercised against **many input rows**, where the rows live
**outside the test code** — an external CSV / JSON / Excel file checked into the repo. Add a row, get a
case; you never copy-paste a test method to cover a new input.

It is *not*:

- a **builder** constructing one richly-configured object in code (that's `qa-java:test-data-builder`; a
  builder makes **one** object well — data-driven feeds **many** rows; they **compose**: a row can drive a
  builder);
- rows pulled from a **live database** at test time (that's `qa-java:db-verification-queries` — a different
  *source*; this skill is about **static files** that are part of the test's arranged world);
- a **cross-browser / cross-device matrix** (that's `qa-java:browser-cloud-setup` — parameterizing the
  *environment*, not the *data*).

> **The discipline this skill encodes** — four ideas, identical across all three stacks:
>
> 1. **Separate data from logic.** The test asserts behaviour **once**; the rows live in a file. One body,
>    N cases. This is the *sanctioned* alternative to the CLAUDE.md ban on `if` / `for` driving assertions —
>    you don't loop inside a test, you **parameterize** it.
> 2. **Bind each row to a typed object, not a raw `Object[]` of strings.** Parse into a `record`/bean with a
>    **real** library (OpenCSV / Jackson / POI), never `line.split(",")`. This is the data-layer analogue of
>    "page objects expose intent, not selectors": a row exposes `case.expectedTax()`, not `row[3]`.
> 3. **Each row is an independent, individually-named case.** A failing row **names the input that broke it**;
>    one row's failure doesn't stop the others; rows run in any order. (TestNG reports each invocation
>    separately; name it via the data object's `toString()` or `ITestResult` parameters.)
> 4. **One logical assertion per row; pick the source for the data's shape.** Inline for a handful; CSV for
>    flat tabular; JSON for nested/hierarchical; Excel **only** when non-technical stakeholders own the sheet.

## Decision matrix — which data source for which job

| Data shape / situation | Source | Mechanism |
|------------------------|--------|-----------|
| A handful of flat rows, owned by engineers, lives with the test | **Inline `@DataProvider`** | `Object[][]` literal returned from the provider |
| Many flat tabular rows (one record per line), engineer-owned | **CSV file** | OpenCSV `CsvToBean` + `@CsvBindByName` → `List<Row>` |
| Nested / hierarchical cases (a row has sub-objects or lists) | **JSON file** | Jackson `readValue(…, new TypeReference<List<Row>>(){})` |
| Tabular data **owned/edited by non-technical stakeholders** | **Excel `.xlsx`** | Apache POI `WorkbookFactory` → bind cells → `List<Row>` |
| Huge dataset (don't hold it all in memory) | any of the above, **lazy** | `@DataProvider` returns `Iterator<Object[]>`, reads row-by-row |
| Rows from a **live DB / API** at test time | not this skill | `qa-java:db-verification-queries` (DB), an API client (HTTP) |
| Each row is a whole complex domain object built in code | not this skill | `qa-java:test-data-builder` (the builder can consume one row) |

**Rule of thumb:** *prefer CSV or JSON in git* (diffable, reviewable, mergeable). Reach for **Excel only**
when the data's owner won't touch a CSV. Use **inline** when there are few enough rows that a separate file
is more friction than it's worth.

## Stack

- Java 21, TestNG 7.x — `@DataProvider` / `@Test(dataProvider = …)`; **no `Thread.sleep`** anywhere
- `com.opencsv:opencsv` — CSV → bean binding (`CsvToBean`, `@CsvBindByName`); robust quoting/escaping
- `com.fasterxml.jackson.core:jackson-databind` — JSON → typed list (`ObjectMapper`, `TypeReference`)
- `org.apache.poi:poi-ooxml` — Excel `.xlsx` reading (`WorkbookFactory`, `XSSFWorkbook`)
- TestNG `Assert`, the actual value first and a message that names the row (one logical assertion per row)
- Test data files under `src/test/resources/data/` — versioned with the tests they feed

```
src/test/
├── java/com/acme/tests/
│   ├── data/
│   │   ├── TaxCase.java            ← the typed row record (CSV/JSON/Excel all bind to it)
│   │   └── TaxCaseProviders.java   ← @DataProvider methods (one per source, reusable class)
│   └── TaxCalculatorTest.java      ← one test body, many rows
└── resources/data/
    ├── tax-cases.csv               ← flat tabular, engineer-owned
    ├── checkout-cases.json         ← nested cases
    └── pricing-cases.xlsx          ← stakeholder-owned sheet
```

## The typed row — bind data to meaning, not to indexes

Every source binds to the **same record**. The test body depends on `TaxCase`, never on a column order or
an array index — so changing the file format (CSV → JSON) never touches a test.

```java
package com.acme.tests.data;

import com.opencsv.bean.CsvBindByName;

public class TaxCase {
    @CsvBindByName(column = "region")
    private String region;
    @CsvBindByName(column = "amount_cents")
    private long amountCents;
    @CsvBindByName(column = "expected_tax")
    private long expectedTaxCents;

    public TaxCase() {
    }

    public TaxCase(String region, long amountCents, long expectedTaxCents) {
        this.region = region;
        this.amountCents = amountCents;
        this.expectedTaxCents = expectedTaxCents;
    }

    public String region() {
        return region;
    }

    public long amountCents() {
        return amountCents;
    }

    public long expectedTaxCents() {
        return expectedTaxCents;
    }

    @Override
    public String toString() {
        return "%s @ %d¢ → %d¢".formatted(region, amountCents, expectedTaxCents);
    }
}
```

> OpenCSV needs the empty constructor and fills the fields; the other constructor is for the inline and Excel sources. The test sees only the
> intent-named getters, and `toString()` names the case so a failing row reports the **input** that broke it, not "row 7".
>
> Why a `record` isn't used here: OpenCSV's `@CsvBindByName` binding needs a mutable no-arg bean. For
> **JSON** (Jackson) and **inline** rows you *can* use a `record TaxCase(String region, long amountCents,
> long expectedTaxCents)` — Jackson binds records natively. Keep the type's **getters intent-named** either
> way; that's the contract the test sees.

## Source 1 — inline `@DataProvider` (the few-rows case)

A `@DataProvider` is a method that returns the rows. `@Test(dataProvider = "…")` runs the body once per row.

```java
public class TaxCalculatorTest {

    @DataProvider(name = "taxCases")
    public Object[][] taxCases() {
        return new Object[][] {
            { "DE", 10_000L, 1_900L },
            { "US-OR", 5_000L, 0L },
            { "GB", 2_000L, 400L },
        };
    }

    @Test(dataProvider = "taxCases")
    public void Should_ChargeTheRegionsTax_When_AnAmountIsTaxed(String region, long amountCents, long expectedTaxCents) {
        long tax = new TaxCalculator().taxFor(region, amountCents);

        Assert.assertEquals(tax, expectedTaxCents, "tax of " + amountCents + " cents in " + region);
    }
}
```

The rows are 19% VAT (DE), no sales tax (US-OR) and 20% VAT (GB); one logical assertion per row.

Each row is reported as a **separate** invocation in TestNG/Allure; the message (or the
typed `toString()` below) makes a failure say **which input** broke, not just "test failed".

## Source 2 — external CSV (OpenCSV bean binding)

For flat tabular data, store it in a CSV and bind each line to the typed record with **OpenCSV** — never
`split(",")` (that breaks on quoted commas, escapes, and embedded newlines). Put the provider in a
**reusable class** so many tests share it.

`src/test/resources/data/tax-cases.csv`:

```csv
region,amount_cents,expected_tax
DE,10000,1900
US-OR,5000,0
GB,2000,400
```

```java
package com.acme.tests.data;

import com.opencsv.bean.CsvToBeanBuilder;
import org.testng.annotations.DataProvider;

import java.io.IOException;
import java.io.InputStream;
import java.io.InputStreamReader;
import java.io.Reader;
import java.nio.charset.StandardCharsets;
import java.util.List;

public final class TaxCaseProviders {

    @DataProvider(name = "csvTaxCases")
    public static Object[][] csvTaxCases() throws IOException {
        try (InputStream stream = TaxCaseProviders.class.getResourceAsStream("/data/tax-cases.csv");
             Reader reader = new InputStreamReader(stream, StandardCharsets.UTF_8)) {
            List<TaxCase> cases = new CsvToBeanBuilder<TaxCase>(reader)
                    .withType(TaxCase.class)
                    .withIgnoreLeadingWhiteSpace(true)
                    .build()
                    .parse();
            return cases.stream().map(row -> new Object[] {row}).toArray(Object[][]::new);
        }
    }
}
```

```java
@Test(dataProvider = "csvTaxCases", dataProviderClass = TaxCaseProviders.class)
public void Should_ChargeTheRowsTax_When_ItsAmountIsTaxed(TaxCase row) {
    long tax = new TaxCalculator().taxFor(row.region(), row.amountCents());

    Assert.assertEquals(tax, row.expectedTaxCents(), "tax of " + row);
}
```

`withType` binds header names to the `@CsvBindByName` fields and `parse()` returns a fully typed
`List<TaxCase>`. The test takes one typed argument, not three loose columns, and its `toString()` names the row.
`dataProviderClass` lets a single provider class feed tests across many test classes — the data lives once.

## Source 3 — external JSON (Jackson, for nested cases)

When a case has **sub-objects or lists** (a CSV can't express nesting cleanly), use JSON + Jackson. Bind the
whole file to a `List<Row>` with a `TypeReference`.

`src/test/resources/data/checkout-cases.json`:

```json
[
  { "name": "two items, one coupon",
    "items": [ { "sku": "A", "qty": 2 }, { "sku": "B", "qty": 1 } ],
    "coupon": "SAVE10", "expectedTotalCents": 4410 },
  { "name": "empty cart",
    "items": [], "coupon": null, "expectedTotalCents": 0 }
]
```

```java
@DataProvider(name = "jsonCheckoutCases")
public static Object[][] jsonCheckoutCases() throws IOException {
    try (InputStream json = TaxCaseProviders.class.getResourceAsStream("/data/checkout-cases.json")) {
        List<CheckoutCase> cases = new ObjectMapper().readValue(json, new TypeReference<>() {});
        return cases.stream().map(row -> new Object[] {row}).toArray(Object[][]::new);
    }
}
```

`CheckoutCase` is a `record` with `String name`, `List<Item> items`, `String coupon`, `long
expectedTotalCents` — Jackson binds records natively. The `name` field is the row's report label.

## Source 4 — external Excel (Apache POI, stakeholder-owned)

Use Excel **only** when non-technical stakeholders own and edit the sheet — it is binary and does not diff or merge in git. Reading `.xlsx` with POI, binding cells to the typed row and the cell-type gotchas → read `references/excel-source.md`.

## Lazy rows for huge datasets — return an `Iterator`

A `@DataProvider` returning `Object[][]` **materializes every row up front**. For a large file, return an
`Iterator<Object[]>` instead — TestNG pulls one row at a time, so memory stays flat.

```java
@DataProvider(name = "bigCsv")
public static Iterator<Object[]> bigCsv() {
    Reader reader = new InputStreamReader(
            TaxCaseProviders.class.getResourceAsStream("/data/many-rows.csv"), StandardCharsets.UTF_8);
    Iterator<TaxCase> rows = new CsvToBeanBuilder<TaxCase>(reader).withType(TaxCase.class).build().iterator();
    return new Iterator<>() {
        public boolean hasNext() {
            return rows.hasNext();
        }

        public Object[] next() {
            return new Object[] {rows.next()};
        }
    };
}
```

## Parallel data rows — `@DataProvider(parallel = true)`, never with Playwright or Appium

When rows are **independent** (they are, by the test-independence rule) **and the test body drives no browser or
device**, run them concurrently to cut wall time. TestNG fans the rows across its data-provider thread pool.

```java
@DataProvider(name = "csvTaxCasesInParallel", parallel = true)
public static Object[][] csvTaxCasesInParallel() throws IOException {
    return csvTaxCases();
}
```

Set the pool size in the suite: `<suite data-provider-thread-count="4">`. Parallel rows demand the test body
hold **no shared mutable state** (CLAUDE.md: no static mutable state) — each invocation must stand alone.

**A Playwright or Appium test class keeps its data providers sequential.** Every row of a class runs on the same
instance, so parallel rows would share its one `page` (or driver) and call Playwright from a thread that did not
create it — Playwright for Java is not thread-safe. J1's `BaseTest` therefore runs the suite with
`parallel="classes"`: the class is the unit of parallelism, and its rows run one after another on its thread
(`qa/java/skills/ui-test-author/playwright/references/lifecycle.md` §1, plan D8). A row that needs its own
context options (a viewport, a locale) is a `@Factory` row instead — one instance per row
(`qa-java:responsive-testing`, `qa-java:language-testing`).

## Anti-patterns

- **`line.split(",")` instead of a CSV library.** Breaks the moment a field contains a comma, a quote, or a
  newline. *Fix:* OpenCSV `CsvToBean` (or Apache Commons CSV) — it handles RFC-4180 quoting for you.
- **Returning `Object[]` of loose strings and indexing in the test.** `args[3]` is a mystery and a column
  reorder silently breaks it. *Fix:* bind to a **typed record** with intent-named getters; pass one typed arg.
- **A `for` loop over rows *inside one `@Test`*.** One failure aborts the rest, and you get **one** result
  for N cases. *Fix:* that's exactly what `@DataProvider` replaces — one invocation per row, each reported.
- **Excel for engineer-owned data.** Binary, un-diffable, un-mergeable, needs POI to read. *Fix:* CSV or
  JSON in git; reserve Excel for sheets a non-technical owner actually maintains.
- **Money as Excel/CSV floating-point.** `0.1 + 0.2` and POI `getNumericCellValue` round-off corrupt totals.
  *Fix:* store **integer cents** (or `BigDecimal`); assert on those.
- **Unnamed rows.** A failure that says "iteration 12 failed" sends you counting lines. *Fix:* a meaningful
  `toString()` in the assertion's message so the **input** is in the failure message.
- **Loading a 100k-row file into `Object[][]`.** Memory blows up at discovery. *Fix:* return
  `Iterator<Object[]>` and read lazily.
- **Secrets or real PII in a committed data file.** It's in git history forever. *Fix:* synthetic data; real
  secrets via env (cross-link `qa-java:test-login-tokens`).

## Examples

**Composing with a builder (the boundary made concrete):** a row supplies the *varying* fields; the
**builder** (`qa-java:test-data-builder`) fills the rest — the ObjectMother default is the unchanging 90%.

```java
@Test(dataProvider = "csvOrderCases", dataProviderClass = OrderCaseProviders.class)
public void Should_GiveTheRowsDiscount_When_TheOrderMatchesIt(OrderCase row) {
    TestOrder order = Orders.standard()
        .region(row.region())
        .subtotalCents(row.subtotalCents())
        .build();

    long discountCents = discountEngine.apply(order);

    Assert.assertEquals(discountCents, row.expectedDiscountCents(), "discount of " + row);
}
```
