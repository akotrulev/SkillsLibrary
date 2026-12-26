#!/usr/bin/env bash
set -euo pipefail

mkdir -p 'src/Helpdesk.Api' 'src/Helpdesk.Api/Tickets'

cat > 'Helpdesk.slnx' <<'EOF'
<Solution>
  <Project Path="src/Helpdesk.Api/Helpdesk.Api.csproj" />
</Solution>
EOF

cat > 'src/Helpdesk.Api/Helpdesk.Api.csproj' <<'EOF'
<Project Sdk="Microsoft.NET.Sdk.Web">
  <PropertyGroup>
    <TargetFramework>net8.0</TargetFramework>
    <Nullable>enable</Nullable>
    <ImplicitUsings>enable</ImplicitUsings>
  </PropertyGroup>
</Project>
EOF

cat > 'src/Helpdesk.Api/Program.cs' <<'EOF'
using Helpdesk.Api.Tickets;

var builder = WebApplication.CreateBuilder(args);
builder.Services.AddSingleton<TicketStore>();

var app = builder.Build();
app.MapGet("/tickets", (Guid? after, TicketStore store) => store.Page(after));
app.MapPost("/tickets", (OpenTicket request, TicketStore store) =>
{
    var ticket = store.Open(request.Subject);
    return Results.Created($"/tickets/{ticket.Id}", ticket);
});
app.Run();
EOF

cat > 'src/Helpdesk.Api/Tickets/TicketStore.cs' <<'EOF'
using System.Collections.Concurrent;

namespace Helpdesk.Api.Tickets;

public sealed record OpenTicket(string Subject);

public sealed record Ticket(Guid Id, string Subject);

public sealed class TicketStore
{
    private const int PageSize = 50;
    private readonly ConcurrentDictionary<Guid, Ticket> _tickets = new();

    public Ticket Open(string subject)
    {
        var ticket = new Ticket(TicketIds.Next(), subject);
        _tickets[ticket.Id] = ticket;
        return ticket;
    }

    public IReadOnlyList<Ticket> Page(Guid? after) =>
        [.. _tickets.Values
            .Where(t => after is null || t.Id.CompareTo(after.Value) > 0)
            .OrderBy(t => t.Id)
            .Take(PageSize)];
}
EOF

cat > 'src/Helpdesk.Api/Tickets/TicketIds.cs' <<'EOF'
namespace Helpdesk.Api.Tickets;

public static class TicketIds
{
    public static Guid Next() => Guid.NewGuid();
}
EOF
