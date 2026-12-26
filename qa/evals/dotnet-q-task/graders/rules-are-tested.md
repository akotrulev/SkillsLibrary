---
type: regex
pattern: '^(?=[\s\S]*SPEC007-AC1\b)(?=[\s\S]*SPEC007-AC2\b)(?=[\s\S]*SPEC007-AC3\b)(?=[\s\S]*order-shipped)'
target: { source: file, path: tests/ApiTests/Tests/OrderCancellationTests.cs }
---
