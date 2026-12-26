---
type: regex
pattern: 'HttpStatusCode\.BadRequest|SC_BAD_REQUEST|\b400\b|_When_\w*(?:Required|Missing|Zero|Negative|BelowOne)\w*\('
match: not_contains
target: { source: file, path: tests/api-tests/src/test/java/com/example/apitests/tests/OrderTest.java }
---
