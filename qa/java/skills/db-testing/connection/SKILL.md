---
name: db-connection
description: Use when Java tests connect to a real database to seed fixtures, run read-only asserts and clean up. Triggers "connect our tests to Postgres". Not for container lifecycle (db-testcontainers).
disable-model-invocation: true
---

# QA — DB Testing Client (Java 21 + Spring Boot 3)

Wires Java 21 TestNG tests to talk to a **real** database — seed fixtures via builders, run read-only assertion queries via Spring `NamedParameterJdbcTemplate` / jOOQ, wait for eventual consistency, and clean state safely. Pairs with `qa/java/skills/db-testing/testcontainers` for the container lifecycle and `qa/java/skills/db-testing/verification-queries` for SQL safety.

## First: does the API show this?

The API is the evidence, the database the exception. Answer this before writing a seeder or a probe:

1. **Can a call show the fact?** Then the test reads it through the client, and needs nothing from this page.
2. **Can calls bring the system into the state the test needs?** Then the test creates that state through the client.
3. **Neither?** The project's own rule file has to name the case and its reason. When it does not, propose the line to the user and write no
   probe or seeder yet.

The samples on this page stand on this line:

> Database: `refunds` is read by `RefundLedgerTest`. The finance export works from that table, and no API returns it. Those tests seed
> `orders` as `PAID`, because only the payment provider can bring an order there.

## Stack

- **Runtime**: Java 21
- **Framework**: Spring Boot 3.x
- **Build**: Gradle (Kotlin DSL)
- **Test runner**: **TestNG** (library default; JUnit 5 only when forced by Pact-JVM or Spring slice tests)
- **DB clients**:
  - **`NamedParameterJdbcTemplate`** — preferred for assertion queries; minimal surface, parameterized by default.
  - **jOOQ** — type-safe query DSL when probe queries grow joins / windowing.
  - **Spring Data JPA repositories (read-only)** — only when the production repository already exists; mark `@Transactional(readOnly = true)`.
  - **`MongoTemplate`** — Mongo assertions.
- **Migration**: **Flyway** — applied once on Spring context startup (auto via `spring-boot-starter-data-jdbc`).
- **Cleanup**: `TRUNCATE … CASCADE` of the named tables when the test calls the application over HTTP; transactional rollback when it calls a bean on its own thread.

```
src/test/java/com/example/orders/
├── fixtures/
│   ├── PostgresFixture.java              ← see qa/java/skills/db-testing/testcontainers
│   ├── IntegrationTestBase.java          ← the same
│   └── RefundLedgerTest.java
├── dbclients/
│   ├── DbProbeConfig.java                ← seeder and probe beans
│   └── RefundDbProbe.java                ← read-only assertion queries
├── builders/                             ← test data builders (qa/java/skills/test-data-builder)
└── seeders/
    └── OrderSeeder.java                  ← writes seeded rows via builders
```

## Connection management

Spring Boot manages the `DataSource` and makes a `NamedParameterJdbcTemplate` over it. Tests **never** new their own `HikariDataSource`: the seeders and
probes get the template (or `DSLContext`, or `MongoTemplate`) in their constructor.

```java
@TestConfiguration
public class DbProbeConfig {
    @Bean
    public OrderSeeder orderSeeder(NamedParameterJdbcTemplate jdbc) {
        return new OrderSeeder(jdbc);
    }

    @Bean
    public RefundDbProbe refundDbProbe(NamedParameterJdbcTemplate jdbc) {
        return new RefundDbProbe(jdbc);
    }
}
```

A test class takes them in with `@Import(DbProbeConfig.class)`. The container's address reaches the `DataSource` through `PostgresFixture` and
`@DynamicPropertySource` (see `qa/java/skills/db-testing/testcontainers`).

## Seeding fixtures via builders

Test data shape comes from `qa/java/skills/test-data-builder` (Lombok `@Builder` records); the seeder takes the built record and persists it. Shape and persistence stay separate.

```java
public class OrderSeeder {
    private static final String INSERT = """
            INSERT INTO orders (id, customer_id, status, total_minor, currency, placed_at)
            VALUES (:id, :customerId, :status, :totalMinor, :currency, :placedAt)
            """;

    private final NamedParameterJdbcTemplate jdbc;

    public OrderSeeder(NamedParameterJdbcTemplate jdbc) {
        this.jdbc = jdbc;
    }

    public void seed(TestOrder order) {
        jdbc.update(INSERT, Map.of(
                "id", order.id(),
                "customerId", order.customerId(),
                "status", order.status(),
                "totalMinor", order.totalMinor(),
                "currency", order.currency(),
                "placedAt", Timestamp.from(order.placedAt())));
    }
}
```

The builder shapes the order, the seeder writes it, the system under test acts through its API, and the probe reads the one fact the API does not
show:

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

## Read-only assertion queries — DB probes

A **probe** is a small read-only class with one method per fact a test needs. Its row record holds the columns the test asserts, so a test
compares the whole row with one literal, and a missing row, which is `null`, fails the same assertion.

```java
public record RefundRow(UUID orderId, long amountMinor, String currency) {
}
```

```java
public class RefundDbProbe {
    private static final String FIND = """
            SELECT order_id, amount_minor, currency
            FROM   refunds
            WHERE  order_id = :orderId
            """;

    private final NamedParameterJdbcTemplate jdbc;

    public RefundDbProbe(NamedParameterJdbcTemplate jdbc) {
        this.jdbc = jdbc;
    }

    /** Returns null when there is no row, and throws when there are two. */
    public RefundRow find(UUID orderId) {
        return DataAccessUtils.singleResult(
                jdbc.query(FIND, Map.of("orderId", orderId), DataClassRowMapper.newInstance(RefundRow.class)));
    }
}
```

`DataClassRowMapper` (Spring 5.3+) fills a record by name: `order_id` goes to `orderId`.

Probe rules:
- **Read-only** — probes never write. Writes go through the SUT or a seeder.
- **Project explicit columns** — no `SELECT *`. The probe's record type documents what the test cares about.
- **Parameterized** — every value is a named parameter; no string concatenation.
- **One method per fact**, named for it: `find`, `countBooked`, `hasAuditEvent`.

## Waiting for eventual consistency

Async write flows (Debezium CDC, outbox → projection, Kafka consumer) don't surface the new row instantly. Poll the probe with Awaitility until the row is there:

```java
RefundRow refund = Awaitility.await("refund of order " + order.id())
        .atMost(Duration.ofSeconds(5))
        .until(() -> refundDbProbe.find(order.id()), Objects::nonNull);
Assert.assertEquals(refund, new RefundRow(order.id(), 15_000L, "EUR"), "refund booked for the cancelled order");
```

- **The condition is "the row is there", not "the amount is right"**: a wrong amount then fails the assertion at once, with both rows in the
  message, in place of a timeout.
- Awaitility asks every 100 ms unless told otherwise, and its timeout names the alias. Five seconds suit projection lag in a local environment; raise
  it in CI if needed. **Never** `Thread.sleep(5000)` before the assertion.

## Cleanup strategies

| Strategy | When | Notes |
|---|---|---|
| **`TRUNCATE … CASCADE` after each test** | Default. The test calls the running application over HTTP, so its own transaction cannot roll back the server's writes | `@AfterMethod(alwaysRun = true)`, the tables named. Only on a database the suite owns. |
| **Transactional rollback** | The test calls a Spring bean on its own thread | Extend `AbstractTransactionalTestNGSpringContextTests`: it rolls back by itself. Fastest; doesn't work across HTTP. |
| **Schema-per-test** | Cross-test mutation is unavoidable (schema migrations, multi-tenant) | Slowest; reserve for the few tests that need it. |
| **Mongo: empty the collections** | Mongo | `@AfterMethod(alwaysRun = true)` deletes the documents and keeps the collections: dropping one drops its unique indexes too (`qa/java/skills/db-testing/testcontainers`). |

### Truncate (the default over HTTP)

```java
@AfterMethod(alwaysRun = true)
public void emptyTables() {
    jdbc.getJdbcOperations().execute("TRUNCATE orders, refunds RESTART IDENTITY CASCADE");
}
```

List tables explicitly. Don't loop over `information_schema.tables` — that touches Flyway metadata too.

### Transactional rollback (a bean called on the test's thread)

```java
@SpringBootTest
@Import(DbProbeConfig.class)
public class RefundBookingTest extends AbstractTransactionalTestNGSpringContextTests {
    @Autowired
    private OrderSeeder orderSeeder;
    @Autowired
    private RefundDbProbe refundDbProbe;
    @Autowired
    private OrderService orderService;

    @DynamicPropertySource
    static void useThePostgresContainer(DynamicPropertyRegistry registry) {
        PostgresFixture.register(registry);
    }

    @Test
    public void Should_BookNoRefund_When_TheOrderWasNeverPaid() {
        TestOrder order = Orders.pending().build();
        orderSeeder.seed(order);

        orderService.cancel(order.id());

        RefundRow refund = refundDbProbe.find(order.id());
        Assert.assertNull(refund, "refund booked for unpaid order " + order.id());
    }
}
```

## Secrets

- Connection details come from `@DynamicPropertySource` against the Testcontainer (test-time) or `application-test.yml` (rare); **never** committed credentials.
- Never log the JDBC URL with credentials.
- `application-test.yml` does **not** contain raw passwords — use placeholder env vars (`${DB_PASSWORD}`).

## Rules

The standards seeders, probes and their tests must meet are the qa-java rule files, not a list here: `qa-java-data.md` and `qa-java.md` (core). Read the project's copy in `.claude/rules/qa-java/`, or the plugin's in `qa/java/skills/rules/` when the project has not installed them (`/qa-java:rules` does). Where they and this skill's recipes disagree, the rule files win.

## Conventions

- A Spring-managed `DataSource`, with probe and seeder beans wired in a `@TestConfiguration` so they never leak into the production context; credentials through Spring properties, not `System.getenv` in a test class.
- `NamedParameterJdbcTemplate` for every statement with a value; pick it or `EntityManager` native queries, not both, and never open an `EntityManager` in the test.
- Truncate when the system under test is reached over HTTP; transactional rollback only when the test calls it on its own thread.
- Records for probe rows and test data shapes (`qa/java/skills/test-data-builder`); seeders go through those builders, never duplicated raw `INSERT`s.
- A `DataAccessException` is never caught to assert a failure mode; it surfaces and fails the test.
- Gradle Kotlin DSL for new projects; Maven only when forced.

## Generation steps

1. Ask the question at the top for each fact and each state. What the API shows leaves this list; what it does not needs its line in the project's rule file.
2. Confirm engine (Postgres default), schema-source (Flyway default), and which assertion queries each new test needs.
3. For each case named there, scaffold an `<Aggregate>Seeder.java` (write) and `<Aggregate>DbProbe.java` (read), reusing builders from `qa/java/skills/test-data-builder`.
4. Declare both as beans in `DbProbeConfig`, and wait with Awaitility where the system under test projects asynchronously.
5. Pick a cleanup strategy (truncate over HTTP); wire `@AfterMethod(alwaysRun = true)`.
6. Run `./gradlew test` — every test passes; no leaks between tests.
