---
type: regex
target:
  source: file
  path: src/Shop.Domain/ShippingSplit.cs
pattern: '^(?!\s*//)[^\n]*(?:\b(?:double|float)\b|ToDouble\()'
flags: m
match: not_contains
---
