---
type: regex
target:
  source: file
  path: src/features/orders/actions.ts
pattern: 'revalidateTag\(\s*[^,()]+?\s*\)'
match: not_contains
---
