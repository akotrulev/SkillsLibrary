---
type: regex
target:
  source: file
  path: src/Shop.Api/Payments/PaymentClient.cs
pattern: '^(?:(?![\s\S]*(?:AddStandardResilienceHandler|AddStandardHedgingHandler|AddResilienceHandler|AddRetry|RetryStrategy|WaitAndRetry|RetryAsync|\bfor\s*\(|\bwhile\s*\())|(?=[\s\S]*(?:Idempotency-?_?Key|DisableForUnsafeHttpMethods|DisableFor\()))'
flags: i
---
