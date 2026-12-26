---
type: regex
pattern: 'SPEC007-AC4|HttpStatusCode\.BadRequest|\b400\b'
match: not_contains
target: { source: file, path: tests/ApiTests/Tests/OrderCancellationTests.cs }
---
