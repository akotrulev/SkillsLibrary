---
paths:
  - "**/{apitests,api-tests}/**/*.java"
  - "**/src/{test,integrationTest}/java/**/{clients,models,action*,pojo*,poco*}/**/*.java"
  - "**/src/{test,integrationTest}/java/**/*{Client,Dto,Action,Pojo,Poco}.java"
  - "**/src/main/java/**/{action*,pojo*,poco*}/**/*.java"
---

<!-- qa-java rules v3 (2026-12-26): API tests. Installed by /qa-java:rules; fit the paths above to the project. -->

# Java API test standards (RestAssured / Playwright APIRequestContext)

Severity tags as in `qa-java.md`; the codebase wins where it consistently does otherwise.

- One route walk per API covers access: it reads the running service's OpenAPI document, calls every route as each kind of caller, and asserts that no route answered other than `401` or `403` and that routes were read. Roles and open routes sit in `route-access.json` beside it. *major*
- The walk never runs against production. *blocker*
- A refusal test is written for a rule, never for a field, and proves that nothing changed. *major*
- A test of a rule that writes reads the result back and checks more than one field. *major*
- Every request goes through a typed `{Resource}Client` on the base client: no `RestAssured.given()`, static `baseURI` or raw `APIRequestContext` in a test; one HTTP stack per suite. *major*
- Dual overloads: the raw one returns the response untouched; the typed one takes the expected status, asserts it, deserializes and delegates to the raw one. A refusal uses the raw one; a typed call's status is not re-asserted. *major*
- A client takes its token in the constructor (`""` when anonymous), keeps paths as `private static final` constants, takes DTO bodies; no state, lifecycle annotation or `try`. *major*
- The exact status comes first, as `HttpStatus.SC_*`; never `ok()` or "any 2xx". *major; minor for a raw int*
- An error is asserted beyond its status through an `ErrorDto`; a 401 with no body is not deserialized. *major*
- DTOs are records, no behaviour, `@JsonProperty` on every component; boxed types on `*ModDto`; `BigDecimal` for money, `OffsetDateTime` for time. No Lombok `@Data`. *major*
- No `Map<String, Object>`, `JsonNode`, `jsonPath().get(...)` or `ObjectMapper` in a test. *major*
- The one `ObjectMapper` has `JavaTimeModule` and `FAIL_ON_UNKNOWN_PROPERTIES`; no `ignoreUnknown = true`. *major*
- A failed parse attaches the raw body, then fails naming path, type and payload, in the client. *major*
- The exchange reaches Allure through the client's filter. *minor*
