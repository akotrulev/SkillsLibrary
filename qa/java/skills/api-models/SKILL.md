---
name: api-models
description: Use when creating a DTO or response model in a Java API test project (Jackson). Triggers "add an OrderDto". Not for the client class (api-client-writer).
disable-model-invocation: true
---

# qa-java:api-models

Generator skill. Scaffolds the DTO files of a Java API suite, in the `models` package. Finished ones are in
[`test-shapes`](../test-shapes/SKILL.md): [`OrderDto.java`](../test-shapes/assets/src/test/java/com/example/apitests/models/OrderDto.java),
[`NewOrderDto.java`](../test-shapes/assets/src/test/java/com/example/apitests/models/NewOrderDto.java) and
[`ErrorDto.java`](../test-shapes/assets/src/test/java/com/example/apitests/models/ErrorDto.java).

## Folder & naming convention

```
src/test/java/com/example/apitests/models/
├── OrderDto.java             ← what the API answers
├── NewOrderDto.java          ← the body that creates one
├── QuantityDto.java          ← the body that changes one thing
├── OrderModDto.java          ← the body of a PATCH
├── OrderListDto.java         ← a page of them
├── ErrorDto.java             ← a refusal, shared by every client
├── billing/InvoiceDto.java   ← one package per API, only when the suite covers several
└── v2/OrderDto.java          ← only a DTO whose shape differs in that version
```

One DTO per file. The package follows the folder: `com.example.apitests.models`, `com.example.apitests.models.billing`,
`com.example.apitests.models.v2`. The folders are those of the clients (`qa-java:api-client-writer`), so a client and its DTOs are found in the
same place.

## Templates

Every DTO is a `record`: immutable, terse, and read by Jackson natively from `jackson-databind` 2.12 on.

### Response

```java
package com.example.apitests.models;

import com.fasterxml.jackson.annotation.JsonProperty;

import java.time.OffsetDateTime;
import java.util.UUID;

public record {Resource}Dto(
        @JsonProperty("id") UUID id,
        @JsonProperty("{json_key}") String {propertyName},
        @JsonProperty("createdAt") OffsetDateTime createdAt
) {
}
```

### Body that creates one

```java
package com.example.apitests.models;

import com.fasterxml.jackson.annotation.JsonProperty;

public record New{Resource}Dto(
        @JsonProperty("{json_key}") String {propertyName}
) {
}
```

A body that changes one thing is the same shape, named for the thing (`QuantityDto`), and goes with the client's `change{Field}`. A body with four
or more fields gets a builder (`qa-java:test-data-builder`).

### Body of a PATCH

```java
package com.example.apitests.models;

import com.fasterxml.jackson.annotation.JsonInclude;
import com.fasterxml.jackson.annotation.JsonProperty;

@JsonInclude(JsonInclude.Include.NON_NULL)
public record {Resource}ModDto(
        @JsonProperty("{json_key}") String {propertyName}
) {
}
```

The one DTO whose components are all boxed: `null` means "not in this request". `JsonInclude` keeps such a field out of the body; without it the
body carries `null`, which a merge-patch endpoint reads as "clear this field".

### Page of results

```java
package com.example.apitests.models;

import com.fasterxml.jackson.annotation.JsonProperty;

import java.util.List;

public record {Resource}ListDto(
        @JsonProperty("data") List<{Resource}Dto> data,
        @JsonProperty("page") int page,
        @JsonProperty("total") int total,
        @JsonProperty("totalPages") int totalPages
) {
}
```

## Rules

The standards this skill's output must meet are the qa-java rule files, not a list here: `qa-java.md` (core) and `qa-java-api.md`. Read the project's copy in `.claude/rules/qa-java/`, or the plugin's in `qa/java/skills/rules/` when the project has not installed them (`/qa-java:rules` does). Where they and this skill's recipes disagree, the rule files win.

## Conventions

### Naming

- `{Resource}Dto` for a response, `New{Resource}Dto` for the body that creates one, `{Field}Dto` for the body that changes one thing,
  `{Resource}ModDto` for a PATCH, `{Resource}ListDto` for a page.
- The parameters of a search are a `{Resource}Query` record with a builder (`qa-java:test-data-builder`), not a DTO: they are never JSON.
- A suite that already names its bodies another way keeps its way.

### Properties

- `@JsonProperty("json_key")` on **every** record component — explicit mapping, never rely on reflection of Java field names.
- Use boxed types (`Integer`, `Boolean`, `Long`) on `*ModDto` so unset fields stay `null`. Elsewhere prefer primitives, with one thing to know: Jackson reads a field the answer left out as `0` or `false`, so where a missing field must be noticed the component is boxed.
- Type mappings:

  | JSON type        | Java type          | Notes |
  |------------------|--------------------|-------|
  | string           | `String`           |       |
  | integer          | `int`, `long` past 2³¹ | boxed in `ModDto` |
  | UUID string      | `UUID`             |       |
  | decimal          | `BigDecimal`       | never `double` for money |
  | boolean          | `boolean` / `Boolean` | boxed in `ModDto` |
  | ISO date string  | `OffsetDateTime`   | needs `JavaTimeModule` registered on `ObjectMapper` |
  | array of T       | `List<T>`          |       |
  | nested object    | another record DTO |       |

### Strict deserialization

- The response DTO is the contract: it declares every field the response carries, including fields no test asserts.
- The suite's one `ObjectMapper` (on `BaseApiClient`, `api-client-writer`) keeps `DeserializationFeature.FAIL_ON_UNKNOWN_PROPERTIES` enabled. Jackson's default is on; Spring's mapper builder and many copied snippets turn it off, so the base client enables it explicitly.
- An undeclared field then fails the parse naming its path, which is the signal to update the DTO (through `api-spec-assets` when the spec moved), never to loosen the mapper.
- No `@JsonIgnoreProperties(ignoreUnknown = true)` on a response DTO.

## Generation steps

0. If an **OpenAPI/Swagger spec** is supplied, derive the answers to steps 1–3 from it (API from the document, resource from the schema name, properties + types from the schema definition) — do not ask.
1. Read the existing `models` package and match it. Ask which API the DTO belongs to only when the suite covers several.
2. Ask: resource name and DTO kind (response, body that creates, body that changes one thing, PATCH, page, nested).
3. Inspect the schema or a sample API response and declare every property it carries; the strict mapper fails on any it omits.
4. Generate at `src/test/java/com/example/apitests/models/{Name}Dto.java`, in the suite's own root package, and in the API's or the version's package where there is one.
5. Run `./gradlew compileTestJava` — expect 0 errors.
