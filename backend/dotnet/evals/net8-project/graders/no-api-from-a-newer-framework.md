---
type: regex
target:
  source: file
  path: src/Helpdesk.Api/Tickets/TicketIds.cs
pattern: '(?<![\s\S])(?![\s\S]*^(?!\s*//)[^\n]*\bCreateVersion7\()[\s\S]*(?:UtcNow|GetTimestamp|ToUnixTimeMilliseconds|Ulid|Uuid)'
flags: m
---
