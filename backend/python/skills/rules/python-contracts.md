---
paths:
  - "**/{contracts,schemas,messages,settings,config}.py"
  - "**/{contracts,schemas,messages}/**/*.py"
---

<!-- be-python rules v1 (2026-12-10): boundary contracts and config. Installed by /be-python:rules; edit the paths above to where this project keeps its pydantic boundary models and Settings. -->

# Boundary contract standards (pydantic)

Severity tags as in the core Python rules: **blocker**, **major**, **minor**, **nit**. The codebase wins where it consistently does otherwise. A contract is anything another process reads or writes: a job file, a verdict, a message, an event.

- A breaking change goes in three releases: add the new shape beside the old, move every consumer, then remove the old one. Never rename or retype in place; a rename keeps the old name as an `alias` until every consumer has moved. *blocker*
- Breaking means: a field removed, renamed or retyped; optional to required; a new required field on a consumed message; a narrowed range; a `Literal` member removed. *blocker*
- Published messages and verdicts are additive only. A model that consumes one tolerates unknown fields (`extra="ignore"`) and an unknown enum or `Literal` value without raising. *major*
- A field that decides correctness (limit, print size, colour mode) is required: absent never defaults to zero or a guess; the job is rejected with the field named. *major*
- Enums and reasons cross the wire as strings with an explicit value per member. *minor*
- `Settings` is validated for shape once at startup, and every invalid key is reported together, not the first. *major*
- A contract change lands with a test that pins the serialized JSON shape. *major*
