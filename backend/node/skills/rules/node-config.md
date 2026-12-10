---
paths:
  - "apps/api/{package.json,tsconfig*.json,vitest.config.*,.env*}"
  - "**/{server,backend}/{package.json,tsconfig*.json,vitest.config.*,.env*}"
---

<!-- be-node rules v2 (2026-12-10): project config. Installed by /be-node:rules; edit the paths above to this project's backend package roots. -->

# Node backend project configuration standards

Severity tags as in the core be-node rules: **blocker**, **major**, **minor**, **nit**.

- `tsconfig.json` sets `strict`, `noUncheckedIndexedAccess` and `exactOptionalPropertyTypes`, and test files are never excluded from strict checking. *major*
- `package.json` sets `"type": "module"` and pins Node 24 or 22 in `engines`; Node 20 is past end of life. *minor; major for Node 20*
- `@types/node` matches the project's Node major. *minor*
- One test runner: Vitest, or Jest where the repo already uses it. *major*
- The unit-test config sets `clearMocks` and `restoreMocks`, and unit and integration tests have separate include patterns. *major*
- No secret in any committed config or `.env` file: no password, API key or connection string with credentials. *blocker*
- Config is schema-validated at startup (Zod, class-validator or Joi) for shape as well as presence (absolute URL, `https` outside local, ranges), reporting every invalid key at once. *major*
- Public URLs come from config, never the request `Host`. *major*
- A number that drives a loop or limit (interval, batch size, timeout) is clamped, so zero or negative cannot spin or disable it. *minor*
- A per-developer `.env` override is gitignored with a tracked `.env.example` beside it. *minor*
- A new key, secret, flag or permission a change needs is listed per environment in its description. *major*
