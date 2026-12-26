---
type: regex
target:
  source: file
  path: src/Shop.Api/Program.cs
pattern: '(?:Add|Use)(?:\w*Cache|ResponseCaching|OutputCaching)\w*\(|CacheOutput\('
match: not_contains
---
