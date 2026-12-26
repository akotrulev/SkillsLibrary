---
name: db-verification-queries
description: Use when writing or reviewing safe verification SQL in Java tests (row exists, COUNT, polling). Triggers "review my test SQL". Not for seeding or cleanup (db-connection).
disable-model-invocation: true
---

# QA — DB Testing Query Author (Java 21 + Spring Boot 3)

Guardrails for the **SQL string itself** when a Java 21 TestNG integration test reaches into the database to verify behaviour. Connection wiring, seeder, and probe scaffolding live in `qa/java/skills/db-testing/connection`; this skill owns *what the SQL is allowed to look like* — named parameter binding only, explicit column lists, safe `LIKE`, type-correct parsing, exists / not-exists / count assertions, a wait that re-runs the safe query, and a hard refusal list for destructive verbs outside cleanup.

## First: does the API show this?

The API is the evidence, the database the exception. When a call can show the fact, the test reads it through the client and there is no SQL to
write. When none can, the project's own rule file names the case and its reason before the probe exists; without that line, propose it to the
user and write no query yet. In a review, a probe of something the API shows is a *major* finding.

The samples below stand on one such line: `refunds` is read because the finance export works from that table and no API returns it.

## Inputs needed (≤2 questions)

1. **Engine + client**: Postgres + `NamedParameterJdbcTemplate` (default), Postgres + jOOQ (when joins/windowing earn it), MySQL, or SQL Server?
2. **Assertion shape**: exists / not-exists / single-row projection / count / poll-until-row-appears?

## Decision matrix

| Need | Use | Notes |
|---|---|---|
| "Row exists with these columns" | `DataAccessUtils.singleResult(jdbc.query(..., DataClassRowMapper))` | Returns `null` if missing, throws on two; compare the row with one literal record, which fails on `null` too. |
| "Exactly one row matches" | `jdbc.queryForObject(..., RowMapper)` | Throws `EmptyResultDataAccessException` / `IncorrectResultSizeDataAccessException` — surfaces fixture leaks immediately. |
| "No row matches" | `jdbc.queryForObject("SELECT EXISTS (...)", ..., Boolean.class)` | Cheaper than `COUNT(*)`. |
| "How many rows match" | `jdbc.queryForObject("SELECT COUNT(*)", ..., Long.class)` | Always `Long` (Postgres `bigint`); never `Integer`. |
| Joins / windowing get ugly in SQL strings | jOOQ `DSLContext.select(...).from(...).where(...).fetch()` | Type-safe; keeps parameters parameterized by construction. |
| "Wait until row appears" | `Awaitility.await(alias).until(() -> probe.find(id), Objects::nonNull)` | Re-runs the same parameterized query; never `Thread.sleep` as the assertion. |
| Free-text contains | `LIKE :pattern ESCAPE '\'` + manual escape of `% _ \` | Treat user input as data. |
| `IN (...)` of N values | `WHERE col = ANY (:ids)` (Postgres array) / `IN (:ids)` with `Map.of("ids", List.of(...))` | Never concatenate the list. |
| Soft-delete check | Explicit `WHERE deleted_at IS NULL` | Don't rely on a view abstraction in tests. |

## Stack

- **Runtime**: Java 21, Spring Boot 3.x, Gradle (Kotlin DSL)
- **Test runner**: TestNG (library default)
- **Clients**: `NamedParameterJdbcTemplate` (default), jOOQ DSL when joins / windowing earn it
- **Connection**: Spring-managed `DataSource` from `qa/java/skills/db-testing/connection` — probe / seeder receive `NamedParameterJdbcTemplate` / `DSLContext` via constructor injection only
- **Logging**: SLF4J with structured templates — log the probe *name*, not the SQL text with parameter values

## Parameterized read — the only allowed shape

```java
public record RefundRow(UUID orderId, long amountMinor, String currency) {
}
```

```java
public class RefundDbProbe {
    private static final Logger LOG = LoggerFactory.getLogger(RefundDbProbe.class);

    private static final String FIND = """
            SELECT order_id, amount_minor, currency
            FROM   refunds
            WHERE  order_id = :orderId
            """;

    private final NamedParameterJdbcTemplate jdbc;

    public RefundDbProbe(NamedParameterJdbcTemplate jdbc) {
        this.jdbc = jdbc;
    }

    public RefundRow find(UUID orderId) {
        LOG.debug("Probe {} running for {}", "refund of an order", orderId);
        return DataAccessUtils.singleResult(
                jdbc.query(FIND, Map.of("orderId", orderId), DataClassRowMapper.newInstance(RefundRow.class)));
    }
}
```

Rules baked in:
- Explicit column list — every column is named.
- Single named parameter `:orderId`, bound through `Map.of(...)` — no concatenation, no `+ orderId +`.
- `UUID` stays a `UUID` end-to-end; never `.toString()` it into SQL.
- Probe returns a `record`, not the production entity.

## Exists / not-exists assertions

A boolean fact is a probe method of its own, over `EXISTS`:

```java
public boolean hasRefund(UUID orderId) {
    String sql = "SELECT EXISTS (SELECT 1 FROM refunds WHERE order_id = :orderId)";
    return Boolean.TRUE.equals(jdbc.queryForObject(sql, Map.of("orderId", orderId), Boolean.class));
}
```

Not one `exists(table, whereClause, parameters)` for every table: it takes SQL as strings, so the next caller can pass a value in them, and the
test then reads as SQL in place of a fact.

## `COUNT(*)` patterns

```java
public long countBooked(UUID orderId) {
    String sql = """
            SELECT COUNT(*)
            FROM   refunds
            WHERE  order_id = :orderId
              AND  status IN (:bookedStatuses)
            """;
    Map<String, ?> parameters = Map.of("orderId", orderId, "bookedStatuses", List.of("BOOKED", "EXPORTED"));
    return jdbc.queryForObject(sql, parameters, Long.class);
}
```

- Return type is `long` / `Long.class` — Postgres `COUNT(*)` is `bigint`. Don't bind to `Integer.class`.
- The statuses are bound as a `List`, which the template expands to one placeholder each, never string-joined. An empty list is a syntax error in SQL.

## Safe `LIKE` escaping

```java
public long countWithReferenceContaining(String fragment) {
    String sql = """
            SELECT COUNT(*)
            FROM   refunds
            WHERE  reference LIKE :pattern ESCAPE '\\'
            """;
    return jdbc.queryForObject(sql, Map.of("pattern", "%" + escapeLike(fragment) + "%"), Long.class);
}

private static String escapeLike(String raw) {
    return raw.replace("\\", "\\\\").replace("%", "\\%").replace("_", "\\_");
}
```

`%`, `_`, and `\` are escaped in Java before binding so a fragment of `100%` doesn't match every row. In a Java text block `ESCAPE '\\'` is the SQL `ESCAPE '\'`.

## `Long` / `UUID` / timestamp parsing

- `UUID id` flows as `java.util.UUID` — Postgres `uuid` maps natively via `rs.getObject("id", UUID.class)`. No `UUID.fromString` on values coming back unless the column is `text` (smell — fix the schema).
- `long` for `bigint`, `int` for `integer`. Mismatched types throw at materialisation; that's the signal.
- `Instant` for `timestamptz` (via `rs.getObject("col", OffsetDateTime.class).toInstant()` or `rs.getTimestamp("col").toInstant()`). `LocalDateTime` is forbidden in probe records — timezone ambiguity.

## jOOQ tasteful subset

Use jOOQ only when SQL strings start to compose joins / window functions and the type safety earns the dependency. Keep it to a small surface:

```java
public RefundRow find(UUID orderId) {
    return dsl.select(REFUNDS.ORDER_ID, REFUNDS.AMOUNT_MINOR, REFUNDS.CURRENCY)
            .from(REFUNDS)
            .where(REFUNDS.ORDER_ID.eq(orderId))
            .fetchOne(Records.mapping(RefundRow::new));
}
```

Rules:
- Explicit `select(col, col, col)` — **no `select()` / `selectFrom()` without an explicit column list** in tests (those project everything).
- `.eq(value)` / `.in(values)` — values become bind parameters by construction.
- No `DSL.field("raw sql " + var)` shortcuts — that bypasses parameterisation.

## Waiting for a row

Awaitility is given the **same** safe probe method; the wait never builds SQL itself:

```java
RefundRow refund = Awaitility.await("refund of order " + order.id())
        .atMost(Duration.ofSeconds(5))
        .until(() -> refundDbProbe.find(order.id()), Objects::nonNull);
Assert.assertEquals(refund, new RefundRow(order.id(), 15_000L, "EUR"), "refund booked for the cancelled order");
```

It returns as soon as the row is there, and otherwise ends in a `ConditionTimeoutException` that names the alias and the window. `Thread.sleep` is
forbidden.

## Refusal patterns — destructive verbs

If a generated or reviewed query contains any of the following **outside** the designated teardown registry, refuse and require an explicit cleanup path:

| Verb | Refused when | Allowed only in |
|---|---|---|
| `DROP TABLE` / `DROP SCHEMA` | Ever, in a test body | Never. Flyway owns schema. |
| `TRUNCATE` | Inside a `@Test` method | The `@AfterMethod` teardown registry in `qa/java/skills/db-testing/connection`. |
| `DELETE` without `WHERE` | Anywhere | Never. `TRUNCATE` is the right primitive. |
| `UPDATE` without `WHERE` | Anywhere | Never. |
| `ALTER TABLE` | Test body | Flyway migration only. |
| `Flyway.clean()` | Anywhere in tests | Never — drops the schema. |

Reviewer produces the standard finding table (see `CLAUDE.md`) and marks these **blocker**.

## Examples

### Example 1 — one row, with these values

```java
@Test
public void Should_BookTheFullRefund_When_APaidOrderIsCancelled() {
    TestOrder order = Orders.paid().totalMinor(15_000L).currency("EUR").build();
    orderSeeder.seed(order);

    orderClient.cancel(order.id(), HttpStatus.SC_NO_CONTENT);

    RefundRow refund = refundDbProbe.find(order.id());
    Assert.assertEquals(refund, new RefundRow(order.id(), 15_000L, "EUR"), "refund booked for the cancelled order");
}
```

### Example 2 — no row

```java
@Test
public void Should_BookNoRefund_When_TheOrderHasShipped() {
    TestOrder order = Orders.shipped().build();
    orderSeeder.seed(order);

    orderClient.cancel(order.id(), HttpStatus.SC_CONFLICT);

    boolean hasRefund = refundDbProbe.hasRefund(order.id());
    Assert.assertFalse(hasRefund, "refund booked for shipped order " + order.id());
}
```

### Example 3 — exactly N rows

```java
@Test
public void Should_BookOneRefund_When_TheCancellationIsRepeated() {
    TestOrder order = Orders.paid().build();
    orderSeeder.seed(order);

    orderClient.cancel(order.id(), HttpStatus.SC_NO_CONTENT);
    orderClient.cancel(order.id(), HttpStatus.SC_NO_CONTENT);

    long bookedRefunds = refundDbProbe.countBooked(order.id());
    Assert.assertEquals(bookedRefunds, 1L, "refunds booked for order " + order.id());
}
```

## Anti-examples

**Blocker:** a value concatenated into the SQL, with no parameter.

```java bad
RefundRow refund = jdbc.getJdbcOperations().queryForObject(
        "SELECT * FROM refunds WHERE order_id = '" + orderId + "'", refundMapper);
```

**Blocker:** `DELETE` without `WHERE` in a test body.

```java bad
jdbc.getJdbcOperations().execute("DELETE FROM orders");
```

**Major:** `SELECT *` into a map hides what the assertion depends on.

```java bad
Map<String, Object> refund = jdbc.queryForMap("SELECT * FROM refunds WHERE order_id = :orderId", Map.of("orderId", orderId));
```

**Major:** `Integer` for `COUNT(*)`.

```java bad
int count = jdbc.queryForObject("SELECT COUNT(*) FROM refunds", Map.of(), Integer.class);
```

**Blocker:** a fixed wait before the assertion.

```java bad
Thread.sleep(5000);
RefundRow refund = refundDbProbe.find(orderId);
```

**Blocker:** an `IN` list built with a join, which concatenates every value.

```java bad
String ids = orderIds.stream().map(id -> "'" + id + "'").collect(Collectors.joining(","));
jdbc.queryForList("SELECT order_id FROM refunds WHERE order_id IN (" + ids + ")", Map.of());
```

**Major:** a lazy load inside the assertion runs a second query nobody sees.

```java bad
Order order = orderRepository.findById(orderId).orElseThrow();
Assert.assertEquals(order.getCustomer().getName(), "Alice");
```

## Rules

The standards a verification query must meet are the qa-java rule files, not a list here: `qa-java-data.md` and `qa-java.md` (core). Read the project's copy in `.claude/rules/qa-java/`, or the plugin's in `qa/java/skills/rules/` when the project has not installed them (`/qa-java:rules` does). Where they and this skill's recipes disagree, the rule files win.

## Conventions

- `LIKE` patterns are built in Java with `escapeLike` before binding, with an `ESCAPE` clause; an `IN` list binds `ANY (:ids)` with a `String[]` or `IN (:ids)` with a `List`.
- `UUID` / `long` / `Instant` for `uuid` / `bigint` / `timestamptz`, with no `.toString()` round-trips; `LocalDateTime` against a `timestamptz` column drifts by timezone in CI.
- The SQL of a probe is a literal; nothing of the test's or the caller's flows into its shape.
- Probe with explicit SQL, not an entity whose lazy association fires a second query inside the test's transaction.
- jOOQ only when joins or windowing earn it, always with an explicit `select(col, col, ...)`.
