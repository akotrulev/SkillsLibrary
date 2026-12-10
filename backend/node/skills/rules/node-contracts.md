---
paths:
  - "**/{contracts,dtos,dto,events,messages,schemas}/**/*.ts"
  - "**/*.{dto,request,response,event,message,contract,schema}.ts"
---

<!-- be-node rules v2 (2026-12-10): contracts. Installed by /be-node:rules; edit the paths above to where this project keeps its request/response DTOs, schemas and published events. -->

# Contract evolution

Severity tags as in core `node.md`; the codebase wins where it consistently does otherwise. A contract is anything another process reads: a request or response body, a published event or message, a shared package type.

- A breaking change goes in three releases: add the new shape beside the old, move every consumer, then remove the old one. Never rename or retype in place. *blocker*
- Breaking means: a field removed, renamed or retyped; optional to required; a new required request field; a narrowed range or format; an enum member removed or renumbered. *blocker*
- Published events and messages are additive only; a consumer ignores unknown fields and handles an unknown enum value without throwing. *major*
- A schema states its unknown-key policy: `.strict()` for requests that must reject extras, `.passthrough()` or default strip for consumed events, never left implicit. *major*
- Enums cross the wire as strings, with an explicit name per member. *minor*
- `PUT` replaces the whole resource: every field is required, none defaults, `null` never means "leave unchanged"; partial updates are `PATCH`. *major*
- Values with meaning (ids, money, codes) are branded or typed, not bare `string` or `number`, where the project already has such types. *minor*
- A field hidden from the response is hidden from filtering and sorting too. *major*
- The contract change lands with its OpenAPI or schema change and a test that pins the serialized shape. *major*
