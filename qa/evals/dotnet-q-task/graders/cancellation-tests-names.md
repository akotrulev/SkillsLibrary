---
type: regex
pattern: '\[Test(?:Case(?:Source)?)?\b[^\n]*\]\s*(?:\[[^\n]*\]\s*)*public (?:async )?(?:Task|void) (?!Should_[A-Z][A-Za-z0-9]*_When_[A-Z][A-Za-z0-9]*\()|\bShould_\w{64,}\('
match: not_contains
target: { source: file, path: tests/ApiTests/Tests/OrderCancellationTests.cs }
---
