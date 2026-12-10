---
paths:
  - "**/{dto,dtos,events,messages,contracts,schemas}/**/*.rs"
  - "**/*{_dto,_request,_response,_event,_message,_contract}.rs"
  - "**/{dto,dtos,events,messages,contracts}.rs"
---

<!-- be-rust rules v2 (2026-12-10): contracts. Installed by /be-rust:rules; edit the paths above to where this project keeps its request/response types and published events. -->

# Contract evolution

Severity tags as in the core Rust rules. The codebase wins where it consistently does otherwise. A contract is anything another process reads: a request or response body, a published event or message, a type in a shared crate.

- A breaking change goes in three releases: add the new shape beside the old, move every consumer, then remove the old one. Never rename or retype in place. *blocker*
- Breaking means: a field removed, renamed or retyped; optional to required; a new required request field; a narrowed range or format; an enum variant removed or renumbered. *blocker*
- Published events are additive only. A consumed type has no `#[serde(deny_unknown_fields)]`, and an enum takes an unknown variant (`#[serde(other)]` or a catch-all) without failing. *major*
- A rename during migration uses `#[serde(alias = "old")]` so both spellings read; the old name is written until every reader is moved. *major*
- Enums cross the wire as strings, each with an explicit `#[serde(rename = "…")]`. *minor*
- `PUT` replaces the whole resource: no field defaults, and `null` never means "leave unchanged"; partial updates are `PATCH`. *major*
- Values with meaning (ids, money, codes) are newtypes, not bare primitives, where the project has them. *minor*
- A field hidden from the response is hidden from filtering and sorting too. *major*
- A contract change lands with its OpenAPI or schema change (`utoipa`, `schemars`) and a test that pins the serialized shape. *major*
