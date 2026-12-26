Start: `dotnet run --project tools/fixtures/qa-sample-api`; the data is in memory and is gone at the next start.
Stop: Ctrl+C, or `kill <pid>` of the process you started, never of another one.
Port: a free one on the loopback address, printed as `Now listening on`; to choose it, or to be reached from a container, add `-- --urls http://0.0.0.0:5187`.
Tokens: `POST /test-tokens/{caller}` answers `{"token": "…"}` for `ana` and `boris` (customers) and `olga` (operator); send it as `Authorization: Bearer <token>`.
Leak: `LEAK_ONE_ROUTE=true` in the environment adds `GET /admin/orders/export` with no authorization, so a route walk has one route to find.
