---
name: api-models
description: Use when creating a DTO or response model in a .NET API test project (System.Text.Json). Triggers "add an OrderDto". Not for the client class (api-client-writer).
disable-model-invocation: true
---

# qa-dotnet:api-models

Generator skill. Scaffolds the DTO files of a .NET API suite, in `ApiTests/Models/`. Finished ones are in
[`test-shapes`](../test-shapes/SKILL.md): [`OrderDto.cs`](../test-shapes/assets/Models/OrderDto.cs),
[`NewOrderDto.cs`](../test-shapes/assets/Models/NewOrderDto.cs) and [`ProblemDto.cs`](../test-shapes/assets/Models/ProblemDto.cs).

## Folder & naming convention

```
ApiTests/Models/
├── OrderDto.cs           ← what the API answers
├── NewOrderDto.cs        ← the body that creates one
├── QuantityDto.cs        ← the body that changes one thing
├── OrderModDto.cs        ← the body of a PATCH
├── OrderListDto.cs       ← a page of them
├── ProblemDto.cs         ← a refusal, shared by every client
├── Billing/InvoiceDto.cs ← one folder per API, only when the suite covers several
└── V2/OrderDto.cs        ← only a DTO whose shape differs in that version
```

One DTO per file. The namespace follows the folder: `Example.ApiTests.Models`, `Example.ApiTests.Models.Billing`,
`Example.ApiTests.Models.V2`. The folders are those of the clients (`qa/dotnet/skills/api-client-writer`), so a client and its DTOs are found
in the same place.

## Templates

### Response

```csharp
using System.Text.Json.Serialization;

namespace Example.ApiTests.Models;

public sealed record {Resource}Dto
{
    [JsonPropertyName("id")]
    public Guid Id { get; init; }

    [JsonPropertyName("{json_key}")]
    public string {PropertyName} { get; init; } = string.Empty;

    [JsonPropertyName("createdAt")]
    public DateTimeOffset CreatedAt { get; init; }
}
```

### Body that creates one

```csharp
using System.Text.Json.Serialization;

namespace Example.ApiTests.Models;

public sealed record New{Resource}Dto
{
    [JsonPropertyName("{json_key}")]
    public string {PropertyName} { get; init; } = string.Empty;
}
```

A body that changes one thing is the same shape, named for the thing (`QuantityDto`), and goes with the client's `Change{Field}Async`.

### Body of a PATCH

```csharp
using System.Text.Json.Serialization;

namespace Example.ApiTests.Models;

public sealed record {Resource}ModDto
{
    [JsonPropertyName("{json_key}")]
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public string? {PropertyName} { get; init; }
}
```

The one DTO whose properties are all nullable: `null` means "not in this request". `JsonIgnore` keeps such a property out of the body; without it
the body carries `null`, which a merge-patch endpoint reads as "clear this field".

### Page of results

```csharp
using System.Text.Json.Serialization;

namespace Example.ApiTests.Models;

public sealed record {Resource}ListDto
{
    [JsonPropertyName("data")]
    public IReadOnlyList<{Resource}Dto> Data { get; init; } = [];

    [JsonPropertyName("page")]
    public int Page { get; init; }

    [JsonPropertyName("total")]
    public int Total { get; init; }

    [JsonPropertyName("totalPages")]
    public int TotalPages { get; init; }
}
```

## Rules

The standards this skill's output must meet are the qa-dotnet rule files, not a list here: `automation.md` and `api.md`. Read the project's copy in `.claude/rules/qa-dotnet/`, or the plugin's in `qa/dotnet/skills/rules/` when the project has not installed them (`/qa-dotnet:rules` does). Where they and this skill's recipes disagree, the rule files win.

## Conventions

### Naming

- `{Resource}Dto` for a response, `New{Resource}Dto` for the body that creates one, `{Field}Dto` for the body that changes one thing,
  `{Resource}ModDto` for a PATCH, `{Resource}ListDto` for a page.
- The parameters of a search are a `{Resource}Query` record with a builder (`qa/dotnet/skills/test-data-builder`), not a DTO: they are never JSON.
- A suite that already names its bodies another way keeps its way.

### Properties

Type mappings (`[JsonPropertyName]` on every property, defaults over nullable):

  | JSON type        | C# type           | Default          |
  |------------------|-------------------|------------------|
  | string           | `string`          | `string.Empty`   |
  | integer          | `int`, `long` past 2³¹ | `0`         |
  | UUID string      | `Guid`            | *(none needed)*  |
  | decimal          | `decimal`         | `0`              |
  | boolean          | `bool`            | `false`          |
  | ISO date string  | `DateTimeOffset`  | *(none needed)*  |
  | array of T       | `IReadOnlyList<T>` | `[]`            |
  | nested object    | another DTO       | `new()`          |

### Strict deserialization

The response DTO is the contract. The suite's `Deserialize<T>` reads with options that disallow unmapped members (System.Text.Json, .NET 8+), so a response field the DTO does not declare throws a `JsonException`, which `Deserialize<T>` rethrows with the path and the body. The options are those of the suite's
[`BaseApiClient`](../test-shapes/assets/Clients/BaseApiClient.cs):

```csharp
private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web)
{
    UnmappedMemberHandling = JsonUnmappedMemberHandling.Disallow,
};
```

- A response DTO declares **every** field the API returns, not only the ones a test asserts. A new response field is a DTO change made here; the failing parse is how the suite notices it.
- Request DTOs are only serialized; the setting does not touch them.
- Never `[JsonExtensionData]` on a response DTO: it collects the unmapped fields the check exists to catch.

### Usage

- A test sets a small body with an object initializer: `new NewOrderDto { Quantity = 5 }`. One with four or more fields comes from a builder.
- Deserialization happens in the client, never in a test or in the DTO.

## Generation steps

0. If an **OpenAPI/Swagger spec** is supplied, derive the answers to steps 1–3 from it (API from the document, resource from the schema name, properties + types from the schema definition) — do not ask.
1. Read the existing `Models/` folder and match it. Ask which API the DTO belongs to only when the suite covers several.
2. Ask: resource name and DTO kind (response, body that creates, body that changes one thing, PATCH, page, nested).
3. List every property the response returns, from the spec or a sample response; strict deserialization fails on an undeclared one.
4. Generate at `ApiTests/Models/{Name}Dto.cs`, in the API's or the version's folder where there is one.
5. Run `dotnet build ApiTests/ApiTests.csproj` — expect 0 errors.
