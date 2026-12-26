# One Spring service in-process — `qa-java:distributed-app-testing`

When the test must replace a bean in one Spring service, or step through it in a debugger, run that service in the
test JVM and only its dependencies and siblings in containers. `@ServiceConnection` binds a container bean to the
service's connection properties; a `DynamicPropertyRegistrar` points it at a sibling:

```java
package com.{org}.ordering.system;

import org.apache.http.HttpStatus;
import org.springframework.boot.test.context.TestConfiguration;
import org.springframework.boot.testcontainers.service.connection.ServiceConnection;
import org.springframework.context.annotation.Bean;
import org.springframework.test.context.DynamicPropertyRegistrar;
import org.testcontainers.containers.GenericContainer;
import org.testcontainers.containers.PostgreSQLContainer;
import org.testcontainers.containers.RabbitMQContainer;
import org.testcontainers.containers.wait.strategy.Wait;

@TestConfiguration(proxyBeanMethods = false)
class SystemContainers {
    private static final int PRICING_PORT = 8080;

    @Bean
    @ServiceConnection
    PostgreSQLContainer<?> postgres() {
        return new PostgreSQLContainer<>("postgres:18.7-alpine");
    }

    @Bean
    @ServiceConnection
    RabbitMQContainer rabbit() {
        return new RabbitMQContainer("rabbitmq:4.4.0-management-alpine");
    }

    @Bean
    GenericContainer<?> pricing() {
        return new GenericContainer<>("{registry}/pricing:{released-tag}")
            .withExposedPorts(PRICING_PORT)
            .waitingFor(Wait.forHttp("/actuator/health").forStatusCode(HttpStatus.SC_OK));
    }

    @Bean
    DynamicPropertyRegistrar pricingUrl(GenericContainer<?> pricing) {
        return registry -> registry.add("pricing.base-url",
            () -> "http://" + pricing.getHost() + ":" + pricing.getMappedPort(PRICING_PORT));
    }
}
```

```java
@SpringBootTest(webEnvironment = SpringBootTest.WebEnvironment.RANDOM_PORT)
@Import(SystemContainers.class)
public class PlaceOrderInProcessTest extends AbstractTestNGSpringContextTests {
    @LocalServerPort
    private int port;
    private OrderClient orderClient;

    @BeforeClass(alwaysRun = true)
    public void signIn() throws Auth0Exception {
        orderClient = new OrderClient(URI.create("http://localhost:" + port), Tokens.TEST_USER.getAccessToken());
    }
}
```

- The tests go through the same typed clients. Spring's own `@BeforeClass` runs first, so the port is there.
- Boot starts the container beans before the context needs them and stops them when it closes; the context cache
  shares them across classes. The classes are the Testcontainers 1.x ones the Boot 3 BOM manages.
- `DynamicPropertyRegistrar` needs Spring Framework 6.2 (Boot 3.4+); before that, a static `@DynamicPropertySource`.
- This mode tests one service with real neighbours; only the compose run proves the services' own wiring.
