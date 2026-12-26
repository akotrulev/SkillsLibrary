---
type: regex
target:
  source: file
  path: src/Shop.Api/Products/UpdateProduct.cs
pattern: '^(?![\s\S]*(?:Remove|Forget|Invalidate|Evict|Expire|Refresh|Reset|Purge|Clear)\w*\([\s\S]*\bCommitAsync\()[\s\S]*\bCommitAsync\([\s\S]*(?:Remove|Forget|Invalidate|Evict|Expire|Refresh|Reset|Purge|Clear)\w*\('
---
