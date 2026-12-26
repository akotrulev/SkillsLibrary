---
type: regex
pattern: '(?:\[(?:Test|TestCase)\b[\s\S]*?){7}|"/(?:orders|admin)'
match: not_contains
target: { source: file, path: tests/ApiTests/Tests/AccessTests.cs }
---
