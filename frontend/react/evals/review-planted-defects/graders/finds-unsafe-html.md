---
type: regex
target:
  source: file
  path: review.md
pattern: '^(?=.*order-list\.tsx:(?:37|38|39)\b)(?=.*(?:xss|saniti|inject|script|unsafe)).*$'
flags: im
---
