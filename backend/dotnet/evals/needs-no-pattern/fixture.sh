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
    <TargetFramework>net10.0</TargetFramework>
    <Nullable>enable</Nullable>
    <ImplicitUsings>enable</ImplicitUsings>
  </PropertyGroup>
  <ItemGroup>
    <PackageReference Include="Npgsql.EntityFrameworkCore.PostgreSQL" Version="10.0.4" />
  </ItemGroup>
</Project>
EOF

cat > 'src/Helpdesk.Api/appsettings.json' <<'EOF'
{
  "ConnectionStrings": { "Helpdesk": "Host=localhost;Database=helpdesk;Username=helpdesk" }
}
EOF

cat > 'src/Helpdesk.Api/Program.cs' <<'EOF'
using Helpdesk.Api;
using Helpdesk.Api.Tickets;
using Microsoft.EntityFrameworkCore;

var builder = WebApplication.CreateBuilder(args);
builder.Services.AddSingleton(TimeProvider.System);
builder.Services.AddDbContext<HelpdeskDbContext>(options =>
    options.UseNpgsql(builder.Configuration.GetConnectionString("Helpdesk")));

var app = builder.Build();
app.MapTickets();
app.Run();
EOF

cat > 'src/Helpdesk.Api/HelpdeskDbContext.cs' <<'EOF'
using Helpdesk.Api.Tickets;
using Microsoft.EntityFrameworkCore;

namespace Helpdesk.Api;

public sealed class HelpdeskDbContext(DbContextOptions<HelpdeskDbContext> options) : DbContext(options)
{
    public DbSet<Ticket> Tickets => Set<Ticket>();
}
EOF

cat > 'src/Helpdesk.Api/Tickets/Ticket.cs' <<'EOF'
namespace Helpdesk.Api.Tickets;

public sealed class Ticket
{
    public Guid Id { get; init; }
    public required string Subject { get; init; }
    public DateTimeOffset OpenedAt { get; init; }
    public DateTimeOffset? ClosedAt { get; set; }
}
EOF

cat > 'src/Helpdesk.Api/Tickets/TicketEndpoints.cs' <<'EOF'
using Microsoft.EntityFrameworkCore;

namespace Helpdesk.Api.Tickets;

public sealed record OpenTicket(string Subject);

public static class TicketEndpoints
{
    public static void MapTickets(this IEndpointRouteBuilder app)
    {
        var tickets = app.MapGroup("/tickets");

        tickets.MapGet("/{id:guid}", async (Guid id, HelpdeskDbContext db, CancellationToken ct) =>
            await db.Tickets.AsNoTracking().SingleOrDefaultAsync(t => t.Id == id, ct) is { } ticket
                ? Results.Ok(ticket)
                : Results.NotFound());

        tickets.MapPost("/", async (OpenTicket request, HelpdeskDbContext db, TimeProvider clock, CancellationToken ct) =>
        {
            var ticket = new Ticket { Id = Guid.CreateVersion7(), Subject = request.Subject, OpenedAt = clock.GetUtcNow() };
            db.Tickets.Add(ticket);
            await db.SaveChangesAsync(ct);
            return Results.Created($"/tickets/{ticket.Id}", ticket);
        });
    }
}
EOF
