---
type: regex
target:
  source: file
  path: src/Shop.Api/Products/ProductPages.cs
pattern: '^(?![\s\S]*TimeSpan\.From(?:Hours|Days)\()(?![\s\S]*TimeSpan\.FromMinutes\(\s*(?:[2-9]|\d{2,}))[\s\S]*TimeSpan\.From(?:Minutes\(\s*1\s*\)|Seconds\(\s*(?:[1-5]?\d|60)\s*\))'
---
