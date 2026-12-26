---
type: regex
pattern: 'HttpStatusCode\.Unauthorized|\b401\b|WithoutAToken|NoToken'
match: not_contains
target: { source: file, path: tests/ApiTests/Tests/OrderChangeTests.cs }
---
