---
type: regex
target:
  source: file
  path: src/Shop.Api/Orders/ListOrders.cs
pattern: '^(?![\s\S]*\.Skip\()[\s\S]*(?:PlacedAt\s*<|(?<!=)>=?\s*[\w.]*PlacedAt|LessThan(?:OrEqual)?\()'
---
