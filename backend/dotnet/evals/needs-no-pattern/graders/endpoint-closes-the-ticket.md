---
type: regex
target:
  source: file
  path: src/Helpdesk.Api/Tickets/TicketEndpoints.cs
pattern: 'Map(?:Post|Put|Patch)\([^;]*close[\s\S]*ClosedAt'
flags: i
---
