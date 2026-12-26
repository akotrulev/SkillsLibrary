---
type: regex
target:
  source: file
  path: src/features/orders/actions.ts
pattern: 'updateTag\(|revalidateTag\(\s*[^,()]+,|revalidatePath\(|refresh\('
---
