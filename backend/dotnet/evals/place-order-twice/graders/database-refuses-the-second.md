---
type: regex
target:
  source: file
  path: src/Shop.Api/ShopDbContext.cs
pattern: '\.IsUnique\(\s*\)|HasAlternateKey\(|HasKey\([^;]*\.\w*(?:Key|RequestId)\b'
---
