#!/usr/bin/env bash
set -euo pipefail

mkdir -p 'src/Shop.Api' 'src/Shop.Api/Migrations'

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
    <PackageReference Include="Microsoft.EntityFrameworkCore.Design" Version="10.0.16" PrivateAssets="all" />
    <PackageReference Include="Npgsql.EntityFrameworkCore.PostgreSQL" Version="10.0.4" />
  </ItemGroup>
</Project>
EOF

cat > 'src/Shop.Api/appsettings.json' <<'EOF'
{
  "ConnectionStrings": { "Shop": "Host=localhost;Database=shop;Username=shop" }
}
EOF

cat > 'src/Shop.Api/appsettings.Staging.json' <<'EOF'
{
  "ConnectionStrings": { "Shop": "Host=staging-db.shop.example;Database=shop;Username=shop_deploy;SSL Mode=Require" }
}
EOF

cat > 'src/Shop.Api/Program.cs' <<'EOF'
using Microsoft.EntityFrameworkCore;
using Shop.Api;

var builder = WebApplication.CreateBuilder(args);
builder.Services.AddDbContext<ShopDbContext>(options =>
    options.UseNpgsql(builder.Configuration.GetConnectionString("Shop")));

var app = builder.Build();
app.MapGet("/orders/{id:guid}", async (Guid id, ShopDbContext db, CancellationToken ct) =>
    await db.Orders.AsNoTracking().SingleOrDefaultAsync(o => o.Id == id, ct) is { } order
        ? Results.Ok(order)
        : Results.NotFound());
app.Run();
EOF

cat > 'src/Shop.Api/ShopDbContext.cs' <<'EOF'
using Microsoft.EntityFrameworkCore;

namespace Shop.Api;

public sealed class Order
{
    public Guid Id { get; init; }
    public Guid CustomerId { get; init; }
    public string? DeliveryNote { get; set; }
}

public sealed class ShopDbContext(DbContextOptions<ShopDbContext> options) : DbContext(options)
{
    public DbSet<Order> Orders => Set<Order>();

    protected override void OnModelCreating(ModelBuilder modelBuilder) =>
        modelBuilder.Entity<Order>(order =>
        {
            order.ToTable("orders");
            order.Property(o => o.DeliveryNote).HasMaxLength(500);
        });
}
EOF

cat > 'src/Shop.Api/Migrations/20261102090000_CreateOrders.cs' <<'EOF'
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;

namespace Shop.Api.Migrations;

[DbContext(typeof(ShopDbContext))]
[Migration("20261102090000_CreateOrders")]
public sealed class CreateOrders : Migration
{
    protected override void Up(MigrationBuilder migrationBuilder) =>
        migrationBuilder.CreateTable(
            name: "orders",
            columns: table => new
            {
                Id = table.Column<Guid>(type: "uuid", nullable: false),
                CustomerId = table.Column<Guid>(type: "uuid", nullable: false),
            },
            constraints: table => table.PrimaryKey("PK_orders", order => order.Id));

    protected override void Down(MigrationBuilder migrationBuilder) =>
        migrationBuilder.DropTable(name: "orders");
}
EOF

cat > 'src/Shop.Api/Migrations/20261221140000_AddDeliveryNote.cs' <<'EOF'
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;

namespace Shop.Api.Migrations;

[DbContext(typeof(ShopDbContext))]
[Migration("20261221140000_AddDeliveryNote")]
public sealed class AddDeliveryNote : Migration
{
    protected override void Up(MigrationBuilder migrationBuilder) =>
        migrationBuilder.AddColumn<string>(
            name: "DeliveryNote",
            table: "orders",
            type: "character varying(500)",
            maxLength: 500,
            nullable: true);

    protected override void Down(MigrationBuilder migrationBuilder) =>
        migrationBuilder.DropColumn(name: "DeliveryNote", table: "orders");
}
EOF

cat > 'src/Shop.Api/Migrations/ShopDbContextModelSnapshot.cs' <<'EOF'
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Npgsql.EntityFrameworkCore.PostgreSQL.Metadata;

namespace Shop.Api.Migrations;

[DbContext(typeof(ShopDbContext))]
public sealed class ShopDbContextModelSnapshot : ModelSnapshot
{
    protected override void BuildModel(ModelBuilder modelBuilder)
    {
        modelBuilder
            .HasAnnotation("ProductVersion", "10.0.16")
            .HasAnnotation("Relational:MaxIdentifierLength", 63);
        NpgsqlModelBuilderExtensions.UseIdentityByDefaultColumns(modelBuilder);

        modelBuilder.Entity("Shop.Api.Order", order =>
        {
            order.Property<Guid>("Id").ValueGeneratedOnAdd().HasColumnType("uuid");
            order.Property<Guid>("CustomerId").HasColumnType("uuid");
            order.Property<string>("DeliveryNote").HasMaxLength(500).HasColumnType("character varying(500)");
            order.HasKey("Id");
            order.ToTable("orders", (string?)null);
        });
    }
}
EOF
