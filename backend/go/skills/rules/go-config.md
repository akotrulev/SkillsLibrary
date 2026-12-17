---
paths:
  - "**/config/**/*.go"
  - "**/*config*.go"
  - "**/.env.example"
---

<!-- be-go rules v1 (2026-12-17): configuration. Installed by /be-go:rules; edit the paths above to where this project reads its environment and keeps its example file. -->

# Go configuration standards

Severity tags as in the core Go rules: **blocker**, **major**, **minor**, **nit**. The house library is `github.com/caarlos0/env/v11`; a project already on another keeps it and applies the same rules.

- Configuration is one struct, read once, in `main` (`loadConfig`), and passed down. `os.Getenv` and `os.LookupEnv` appear nowhere else; `run` takes an injected `getenv`, so a test passes a map. *major*
- No secret in code, in a committed `.env` or in an example file: no password, client secret, API key, token or connection string with credentials. It comes from an environment variable or a secret store. `.env.example` holds placeholders only. *blocker*
- A required secret or URL carries `required,notEmpty` and no `envDefault`: a default masks both a missing variable and an empty one. *major; blocker when the default is a real credential*
- Every field is validated for shape at start, not only for presence (an absolute URL, `https` outside local, a port range, a duration range), and every invalid key is reported at once through `errors.Join`, so the operator fixes them in one pass. *major*
- A number that drives a loop or a limit (an interval, a batch size, a timeout, a pool size) is clamped, so zero or a negative value cannot spin or disable it. *minor*
- Hosts, URLs and the OTLP endpoint that differ per environment come from the environment, never one hard-coded value. Public URLs come from configuration, never the request's `Host`. *major*
- `Debug` is never the production minimum log level. *blocker*
- A per-developer `.env` is gitignored and has a tracked `.env.example` beside it. *minor*
- A new variable, secret, flag or permission a change needs is listed per environment in its description. *major*
- Variable names are consistent and namespaced (`ORDERS_MAX_LINES`), one spelling across modules. *nit*
- A test that sets the environment uses `t.Setenv`, never with `t.Parallel` (it panics), or passes the `getenv` map. *major*
