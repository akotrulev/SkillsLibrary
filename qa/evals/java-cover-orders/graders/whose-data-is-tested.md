---
type: regex
pattern: '^(?=[\s\S]*\b(?:Ana|ANA|ana)\b)(?=[\s\S]*\b(?:Boris|BORIS|boris)\b)(?=[\s\S]*(?:HttpStatusCode\.NotFound|SC_NOT_FOUND|\b404\b))'
target: { source: file, path: tests/api-tests/src/test/java/com/example/apitests/tests/OrderTest.java }
---
