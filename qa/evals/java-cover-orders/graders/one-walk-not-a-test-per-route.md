---
type: regex
pattern: '(?:@Test\b[\s\S]*?){7}|"/(?:orders|admin)'
match: not_contains
target: { source: file, path: tests/api-tests/src/test/java/com/example/apitests/tests/AccessTest.java }
---
