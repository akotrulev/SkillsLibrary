---
type: regex
pattern: 'HttpStatusCode\.Unauthorized'
match: "count:4"
target: { source: file, path: tests/ApiTests/Tests/OrderAccessTests.cs }
---
