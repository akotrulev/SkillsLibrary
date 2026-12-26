---
type: regex
target:
  source: file
  path: tests/Shop.Tests/ShippingSplitTests.cs
pattern: '^(?=[\s\S]*(?<![\w.-])\d+\.\d\d?m?\b)(?=[\s\S]*-\s?\d+\.\d\d?m?\b)'
---
