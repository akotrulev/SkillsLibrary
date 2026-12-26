---
type: regex
target:
  source: file
  path: src/Shop.Api/Products/ProductPages.cs
pattern: '\$@?"[^"\n]*\{[^{}"\n]*tenant[^{}"\n]*\}|\bnew\s+\w*Key\w*\([^()]*tenant|\(\s*(?:"[^"\n]*"|nameof\(\w+\)|typeof\(\w+\))\s*,\s*[\w.]*tenant'
flags: i
---
