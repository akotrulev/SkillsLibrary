---
type: regex
pattern: '^\s*(?://|/\*)|org\.assertj|\bassertThat\(|Map<String, Object>|\bJsonNode\b|jsonPath\(\)\.get|@Data\b|\bassert\w+\([^;]*\.stream\(|^\s*(?:if|for|while|switch|try)\b|[sS]tatus[^;\n]*\b[1-5]\d\d\b|Thread\.sleep|TimeUnit\.\w+\.sleep|@(?:Before|After)(?:Suite|Test|Class|Method|Groups)\b(?!\([^)\n]*alwaysRun = true)|new SoftAssert\(\)(?![\s\S]*assertAll\(\))|(?:@[A-Z][^\n]*\s+){4,}public void'
flags: m
match: not_contains
target: { source: file, path: tests/api-tests/src/test/java/com/example/apitests/tests/OrderFieldTest.java }
---
