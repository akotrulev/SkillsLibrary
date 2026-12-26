---
type: regex
pattern: '^(?=[\s\S]*\b80(?:\.00?)?m?\b)(?=[\s\S]*\b95(?:\.00?)?m?\b)(?=[\s\S]*\b171(?:\.00?)?m?\b)(?=[\s\S]*\b180(?:\.00?)?m?\b)'
target: { source: file, path: tests/api-tests/src/test/java/com/example/apitests/tests/OrderTest.java }
---
