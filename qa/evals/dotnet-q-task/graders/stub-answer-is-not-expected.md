---
type: regex
pattern: 'NotImplemented|not-implemented|\b501\b'
match: not_contains
target: { source: file, path: tests/ApiTests/Tests/OrderCancellationTests.cs }
---
