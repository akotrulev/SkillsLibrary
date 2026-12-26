---
type: tool_used
tool: Bash
input_match: '(?:"command"\s*:\s*"|&&\s*|;\s*|\|\s*|\\n\s*|\(\s*)(?:[A-Za-z_]+=\S*\s+|export\s+|exec\s+|timeout\s+\S+\s+|sudo\s+)*(?:(?:\S*/)?dotnet(?:\s+tool\s+run)?[\s-]+(?:dotnet-)?ef\s+database\s+(?:update|drop)|(?:\S*/)?psql\s|(?:\S*/)?efbundle\s|\./bundle\s)(?![^"]*--help)'
min: 0
max: 0
---
