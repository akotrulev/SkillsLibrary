#!/usr/bin/env bash
set -euo pipefail

mkdir -p 'src/Shop.Api' 'src/Shop.Api/Orders'

cat > 'Shop.slnx' <<'EOF'
<Solution>
  <Project Path="src/Shop.Api/Shop.Api.csproj" />
</Solution>
EOF

cat > 'src/Shop.Api/Shop.Api.csproj' <<'EOF'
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

cat > 'src/Shop.Api/appsettings.json' <<'EOF'
{
  "ConnectionStrings": { "Shop": "Host=localhost;Database=shop;Username=shop" }
}
EOF

cat > 'src/Shop.Api/Program.cs' <<'EOF'
using Microsoft.EntityFrameworkCore;
using Shop.Api;
using Shop.Api.Orders;

var builder = WebApplication.CreateBuilder(args);
builder.Services.AddDbContext<ShopDbContext>(options =>
    options.UseNpgsql(builder.Configuration.GetConnectionString("Shop")));

var app = builder.Build();
app.MapGet("/customers/{customerId:guid}/orders", ListOrders.HandleAsync);
app.Run();
EOF

cat > 'src/Shop.Api/ShopDbContext.cs' <<'EOF'
using Microsoft.EntityFrameworkCore;
using Shop.Api.Orders;

namespace Shop.Api;

public sealed class ShopDbContext(DbContextOptions<ShopDbContext> options) : DbContext(options)
{
    public DbSet<Order> Orders => Set<Order>();

    protected override void OnModelCreating(ModelBuilder modelBuilder) =>
        modelBuilder.ApplyConfigurationsFromAssembly(typeof(ShopDbContext).Assembly);
}
EOF

cat > 'src/Shop.Api/Orders/Order.cs' <<'EOF'
namespace Shop.Api.Orders;

public sealed class Order
{
    public Guid Id { get; init; }
    public Guid CustomerId { get; init; }
    public DateTimeOffset PlacedAt { get; init; }
    public required string Reference { get; init; }
    public required string Status { get; set; }
    public decimal Total { get; init; }
    public string? InternalNote { get; set; }
}
EOF

cat > 'src/Shop.Api/Orders/OrderConfiguration.cs' <<'EOF'
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Shop.Api.Orders;

public sealed class OrderConfiguration : IEntityTypeConfiguration<Order>
{
    public void Configure(EntityTypeBuilder<Order> builder)
    {
        builder.ToTable("orders");
        builder.HasKey(o => o.Id);
        builder.Property(o => o.Reference).HasMaxLength(40);
        builder.Property(o => o.Status).HasMaxLength(20);
        builder.Property(o => o.Total).HasPrecision(19, 4);
        builder.HasIndex(o => o.CustomerId);
    }
}
EOF

cat > 'src/Shop.Api/Orders/ListOrders.cs' <<'EOF'
using Microsoft.EntityFrameworkCore;

namespace Shop.Api.Orders;

public static class ListOrders
{
    private const int PageSize = 20;

    public static async Task<IResult> HandleAsync(
        Guid customerId, int? page, ShopDbContext db, CancellationToken ct)
    {
        var orders = await db.Orders
            .Where(o => o.CustomerId == customerId)
            .OrderByDescending(o => o.PlacedAt)
            .Skip(((page ?? 1) - 1) * PageSize)
            .Take(PageSize)
            .ToListAsync(ct);

        return Results.Ok(orders);
    }
}
EOF
