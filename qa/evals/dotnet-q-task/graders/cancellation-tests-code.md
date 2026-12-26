---
type: regex
pattern: '^\s*(?://|/\*|#region)|\bvar\s|FluentAssertions|\.Should\(\)|JsonSerializer\.Deserialize|\bJsonNode\b|new HttpClient\(|Assert\.That\([^;]*\.(?:Where|Select|Sum|Count|Any|All|First|Single)\(|^\s*(?:if|for|foreach|while|switch|try|catch)\b|[sS]tatus[^;\n]*\b[1-5]\d\d\b|Thread\.Sleep|Task\.Delay|(?:\[(?!TestCase)[A-Z][^\n]*\]\s*){4,}public (?:async )?(?:Task|void)'
flags: m
match: not_contains
target: { source: file, path: tests/ApiTests/Tests/OrderCancellationTests.cs }
---
