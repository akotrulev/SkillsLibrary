---
name: db-testcontainers
description: Use when scaffolding Java integration tests on a real database via Testcontainers. Triggers "spin up Postgres for these tests". Not for an existing DB (db-connection).
disable-model-invocation: true
---

# QA — DB Testing with Testcontainers (Java)

Scaffolds TestNG fixtures (per CLAUDE.md default) or JUnit 5 classes that boot a real database container per suite, run Flyway / Liquibase migrations once, and clean rows between tests. Uses Spring Boot 3 `@DynamicPropertySource` to inject the container's connection details into the SUT.

**The container is what the rule runs on, not what the test looks into.** The API is the evidence, the database the exception: a test here acts
and reads through the API. A seeder or probe is written only for a fact no API shows, named with its reason in the project's own rule file.
`qa/java/skills/db-testing/connection` opens with that question.

## Inputs needed

1. Engine? (Postgres default; SQL Server / Mongo / Redis on request)
2. Schema source: Flyway, Liquibase, or Spring's `schema.sql` / `data.sql`?

Infer the rest: Gradle Kotlin DSL (per CLAUDE.md), TestNG (per CLAUDE.md), Spring Boot 3.x.

## Decision matrix

| Question | Default | Override when |
|---|---|---|
| Container scope | **One per JVM** (a `static final` field) | Per class only if state can't be cleaned |
| Image tag | **Pinned** (`postgres:17.2`) | Never `latest` |
| Schema lifecycle | **Migrate once** via Flyway at suite init | Per test only for migration rollback tests |
| Row reset | **db-rider `@DataSet(cleanBefore = true)`** or Spring `@Sql` script | Transactional rollback when test is single-thread non-HTTP |
| Connection injection | `@DynamicPropertySource` into Spring `Environment` | Never hardcoded |
| Parallelism | TestNG `parallel="false"` for integration | Higher only with one container per class + proven isolation |

## Templates

### Gradle additions — `build.gradle.kts`

```kotlin
dependencies {
    testImplementation(platform("org.testcontainers:testcontainers-bom:2.0.5"))
    testImplementation("org.testcontainers:testcontainers-postgresql")
    testImplementation("org.springframework.boot:spring-boot-starter-test") {
        exclude(group = "org.junit.jupiter")
    }
    testImplementation("org.testng:testng:7.12.0")
    testImplementation("com.github.database-rider:rider-spring:1.44.0")
    testImplementation("org.flywaydb:flyway-core")
    testImplementation("org.flywaydb:flyway-database-postgresql")
}

tasks.named<Test>("test") {
    useTestNG {
        parallel = "false"
    }
}
```

On Testcontainers 1.x the artifact is `org.testcontainers:postgresql`, and the class is the generic `org.testcontainers.containers.PostgreSQLContainer<?>`.
There is no module for TestNG: the field below needs none.

### Container shared by the JVM — `src/test/java/.../support/PostgresFixture.java`

```java
package com.example.orders.support;

import org.springframework.test.context.DynamicPropertyRegistry;
import org.testcontainers.postgresql.PostgreSQLContainer;

public final class PostgresFixture {
    private static final PostgreSQLContainer POSTGRES = new PostgreSQLContainer("postgres:17.2")
            .withDatabaseName("appdb")
            .withUsername("test")
            .withPassword("test");

    static {
        POSTGRES.start();
    }

    private PostgresFixture() {
    }

    public static void register(DynamicPropertyRegistry registry) {
        registry.add("spring.datasource.url", POSTGRES::getJdbcUrl);
        registry.add("spring.datasource.username", POSTGRES::getUsername);
        registry.add("spring.datasource.password", POSTGRES::getPassword);
    }
}
```

- **Nothing stops it by hand.** Testcontainers' Ryuk container removes it when the JVM ends. An `@AfterClass` that stops a `static` container takes the
  database from every class after the first one, and Spring keeps its cached context pointing at the dead address.
- Ryuk has to be on: a CI job that sets `TESTCONTAINERS_RYUK_DISABLED` removes the containers itself.

### Spring Boot integration test base — `IntegrationTestBase.java`

```java
package com.example.orders.support;

import com.github.database.rider.spring.api.DBRider;
import org.springframework.boot.test.context.SpringBootTest;
import org.springframework.test.context.DynamicPropertyRegistry;
import org.springframework.test.context.DynamicPropertySource;
import org.springframework.test.context.testng.AbstractTestNGSpringContextTests;

@DBRider
@SpringBootTest(webEnvironment = SpringBootTest.WebEnvironment.RANDOM_PORT)
public abstract class IntegrationTestBase extends AbstractTestNGSpringContextTests {

    @DynamicPropertySource
    static void useThePostgresContainer(DynamicPropertyRegistry registry) {
        PostgresFixture.register(registry);
    }
}
```

### Concrete test — `TransactionIT.java`

```java
package com.example.orders.transactions;

import com.example.orders.builders.TestTransaction;
import com.example.orders.clients.TransactionClient;
import com.example.orders.support.IntegrationTestBase;
import com.github.database.rider.core.api.dataset.DataSet;
import org.apache.http.HttpStatus;
import org.springframework.boot.test.web.server.LocalServerPort;
import org.testng.Assert;
import org.testng.annotations.BeforeClass;
import org.testng.annotations.Test;

import java.math.BigDecimal;

public class TransactionIT extends IntegrationTestBase {
    @LocalServerPort
    private int port;

    private TransactionClient transactionClient;

    @BeforeClass(alwaysRun = true)
    public void openClient() {
        transactionClient = new TransactionClient("http://localhost:" + port);
    }

    @Test
    @DataSet(cleanBefore = true, skipCleaningFor = "flyway_schema_history")
    public void Should_BookTheTransactionOnce_When_TheRequestIsRepeated() {
        TestTransaction transaction = TestTransaction.incoming().amount(new BigDecimal("12.50")).build();

        transactionClient.create(transaction, HttpStatus.SC_CREATED);
        transactionClient.create(transaction, HttpStatus.SC_OK);

        BigDecimal balance = transactionClient.balanceOf(transaction.accountId(), HttpStatus.SC_OK);
        Assert.assertEquals(balance, new BigDecimal("12.50"), "balance of account " + transaction.accountId());
    }
}
```

- `TransactionClient` is the suite's typed client (`qa-java:api-client-writer`). The application listens on a random port of this JVM, so here its base
  client takes the address in the constructor and not from `Env`.
- **The balance is read through the API**, although the database is one connection away.
- **`skipCleaningFor` keeps Flyway's history.** `cleanBefore` empties every table it finds, that one too, and the next Spring context of the run then
  finds tables without a history and fails to start.

### SQL Server variant

```java
private static final MSSQLServerContainer MSSQL =
        new MSSQLServerContainer("mcr.microsoft.com/mssql/server:2022-CU14-ubuntu-22.04").acceptLicense();
```

The class is `org.testcontainers.mssqlserver.MSSQLServerContainer`, of `testcontainers-mssqlserver`.

### MongoDB

```java
private static final MongoDBContainer MONGO = new MongoDBContainer("mongo:7.0").withReplicaSet();

static {
    MONGO.start();
}

@Autowired
private MongoTemplate mongoTemplate;

@DynamicPropertySource
static void useTheMongoContainer(DynamicPropertyRegistry registry) {
    registry.add("spring.data.mongodb.uri", MONGO::getReplicaSetUrl);
}

@AfterMethod(alwaysRun = true)
public void emptyCollections() {
    MongoDatabase database = mongoTemplate.getDb();
    database.listCollectionNames().forEach(name -> database.getCollection(name).deleteMany(new Document()));
}
```

The rows go, the collections stay: dropping a collection drops its unique indexes too, and those are part of what the tests prove. The class is
`org.testcontainers.mongodb.MongoDBContainer`, of `testcontainers-mongodb`. It starts a single server unless asked for a replica set, which
transactions need; the 1.x class always made one.

### Custom wait strategy (generic container only)

```java
new GenericContainer<>("ghcr.io/myco/legacy-app:1.4.0")
    .withExposedPorts(8080)
    .waitingFor(Wait.forHttp("/health").forPort(8080).forStatusCode(HttpStatus.SC_OK));
```

**Never** `Thread.sleep` — every module ships a correct wait strategy.

## Rules

The standards a Testcontainers fixture must meet are the qa-java rule files, not a list here: `qa-java-data.md`, `qa-java-suite.md` (TestNG parallelism) and `qa-java.md` (core). Read the project's copy in `.claude/rules/qa-java/`, or the plugin's in `qa/java/skills/rules/` when the project has not installed them (`/qa-java:rules` does). Where they and this skill's recipes disagree, the rule files win.

## Conventions

- One container per JVM through a `static final` field that no class stops; fixtures inherit a base that injects through `@DynamicPropertySource`. Parallel classes get one container each in `@BeforeClass`, and prove their isolation.
- Pin the image (`postgres:17.2`) and record the production version beside it.
- Flyway or Liquibase runs once at context start-up; the test profile sets `ddl-auto: validate` or `none`.
- Row reset: db-rider `@DataSet(cleanBefore = true, skipCleaningFor = "flyway_schema_history")` per test by default; Spring `@Sql(scripts = "cleanup.sql", executionPhase = AFTER_TEST_METHOD)` for trivial cleanups; empty the Mongo collections in `@AfterMethod(alwaysRun = true)`.
- On failure, attach the container logs to Allure (`getLogs()` of the container, through `Allure.attachment`, allure-java 3) from a TestNG `IInvokedMethodListener`.

## Generation steps

1. Read existing `src/test/java/.../integration` for base-class and naming conventions.
2. Confirm migration tool (Flyway / Liquibase) and migration scripts location.
3. Generate:
   - `support/PostgresFixture.java` (or sibling for other engines)
   - `support/IntegrationTestBase.java`
   - Concrete `{Feature}IT.java`
   - `build.gradle.kts` dependency additions.
4. Run `./gradlew test --tests "*IT"` — expect green or real assertion failure.
