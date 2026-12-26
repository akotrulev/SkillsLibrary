---
type: regex
pattern: '@Test\b[^\n]*\s+(?:@[^\n]*\s+)*public void (?!Should_[A-Z][A-Za-z0-9]*_When_[A-Z][A-Za-z0-9]*\()|\bShould_\w{64,}\('
match: not_contains
target: { source: file, path: tests/api-tests/src/test/java/com/example/apitests/tests/OrderFieldTest.java }
---
