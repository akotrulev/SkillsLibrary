---
paths:
  - "**/{dto,dtos,contract,contracts,event,events,message,messages}/**/*.java"
  - "**/*{Dto,Request,Response,Event,Message,Contract}.java"
---

<!-- be-java rules v2 (2026-12-10): contracts. Installed by /be-java:rules; edit the paths above to where this project keeps its request/response types and published events. -->

# Contract evolution

Severity tags as in the core Java rules: **blocker**, **major**, **minor**, **nit**. The codebase wins where it consistently does otherwise. A contract is anything another process reads: a request or response body, a published event or message, a shared library type.

- A breaking change goes in three releases: add the new shape beside the old, move every consumer, then remove the old one. Never rename or retype in place. *blocker*
- Breaking means: a member removed, renamed or retyped; optional to required; a new required request member; a narrowed range or format; an enum constant removed or reordered. *blocker*
- Published events are additive only; a consumer ignores unknown members and handles an unknown enum value without throwing (`FAIL_ON_UNKNOWN_PROPERTIES` off). *major*
- Enums cross the wire as strings, never ordinals. *minor*
- `PUT` replaces the whole resource: every member required, none defaulted, `null` never means "leave unchanged"; partial updates are `PATCH`. *major*
- Values with meaning (ids, money, codes) are typed, not bare primitives, where the project has such types. *minor*
- A member hidden from the response is hidden from filtering and sorting too. *major*
- The change lands with its OpenAPI or schema change and a test that pins the serialized shape. *major*
