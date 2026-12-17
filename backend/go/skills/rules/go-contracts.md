---
paths:
  - "**/api/**/*.yaml"
  - "**/*.gen.go"
  - "**/oapi-codegen*.yaml"
---

<!-- be-go rules v1 (2026-12-17): contracts. Installed by /be-go:rules; edit the paths above to where this project keeps its OpenAPI documents, generator config and generated files. -->

# Contract evolution and generated code

Severity tags as in the core Go rules: **blocker**, **major**, **minor**, **nit**. The codebase wins where it consistently does otherwise. A contract is anything another process reads: a request or response body, a published event or message, a shared library type.

## Evolution

- A breaking change goes in three releases: add the new shape beside the old, move every consumer, then remove the old one. Never rename or retype in place. *blocker*
- Breaking means: a member removed, renamed or retyped; optional to required; a new required request member; a narrowed range or format; an enum member removed or renumbered; an `operationId` renamed (the permission table is keyed on it). *blocker*
- Published events and messages are additive only; a consumer ignores unknown members and handles an unknown enum value without failing. *major*
- Enums cross the wire as strings, with an explicit name per member. *minor*
- `PUT` replaces the whole resource: every member is required, none defaults, and `null` never means "leave unchanged"; partial updates are `PATCH`. *major*
- Values with meaning (ids, money, codes) are typed, not bare primitives, where the project already has such types. *minor*
- A member hidden from the response is hidden from filtering and sorting too. *major*
- The contract change lands with its OpenAPI change and a test that pins the serialized shape. *major*

## Generated files

- `api/openapi.yaml` is the source and a `*.gen.go` file is never edited by hand: change the document or the generator config, then run `go generate ./...` (`//go:generate go tool oapi-codegen …`, the tool pinned by a `tool` directive). *blocker*
- A freshness check runs in CI: `go generate ./... && git diff --exit-code`. A generated file that differs from its source is a defect. *major*
- Shared failures are one `default` response with a `Problem` schema (`application/problem+json`). *minor*

## Shapes the generator gets wrong

- A required scalar a client may omit decodes to its zero value without an error. The field that matters is a pointer in the generated type (`x-go-type: '*T'`) or is validated by its constructor, and the handler reports a `nil` as a field error. *major*
- A response slice is never `nil` where the contract says array: initialise `[]T{}` where the response is built, because a nil slice marshals as `null`. *major*
- `type: integer` without `format` is `int`; state `int32` or `int64`. *minor*

## Money on the wire

- An amount is `type: integer, format: int64` (minor units) or the `Money` object (`amountMinor` and `currency`, both required) mapped with `x-go-type: money.Money`, whose `UnmarshalJSON` refuses a missing field and any non-integer amount. *blocker*
- A decimal (a rate, a percentage, a fractional quantity) is `type: string` with a `pattern`, never a JSON number. A **required** decimal is `x-go-type: '*decimal.Decimal'`: the plain form generates a non-pointer `Decimal`, and a missing or `null` field decodes to `0` with no error, which turns an absent rate into a zero fee. *blocker*
- A `type: number` money field is a blocker, raised with the contract's owner: oapi-codegen maps it to `float32` (`16777217` becomes `16777216`), and `format: double` to `float64`. *blocker*
