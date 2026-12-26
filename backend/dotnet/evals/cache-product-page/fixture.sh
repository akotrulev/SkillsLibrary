#!/usr/bin/env bash
set -euo pipefail

mkdir -p 'src/Shop.Api' 'src/Shop.Api/Products'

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
using Shop.Api.Products;

var builder = WebApplication.CreateBuilder(args);
builder.Services.AddHttpContextAccessor();
builder.Services.AddScoped<ICurrentTenant, HostNameTenant>();
builder.Services.AddDbContext<ShopDbContext>(options =>
    options.UseNpgsql(builder.Configuration.GetConnectionString("Shop")));
builder.Services.AddScoped<ProductPages>();
builder.Services.AddScoped<UpdateProductHandler>();

var app = builder.Build();
app.MapGet("/products/{slug}", async (string slug, ProductPages pages, CancellationToken ct) =>
    await pages.GetAsync(slug, ct) is { } page ? Results.Ok(page) : Results.NotFound());
app.MapPut("/products/{id:guid}", async (Guid id, UpdateProduct command, UpdateProductHandler handler, CancellationToken ct) =>
    await handler.HandleAsync(id, command, ct) ? Results.NoContent() : Results.NotFound());
app.Run();
EOF

cat > 'src/Shop.Api/CurrentTenant.cs' <<'EOF'
namespace Shop.Api;

public interface ICurrentTenant
{
    string Id { get; }
}

public sealed class HostNameTenant(IHttpContextAccessor accessor) : ICurrentTenant
{
    public string Id =>
        accessor.HttpContext?.Request.Host.Host.Split('.')[0]
        ?? throw new InvalidOperationException("There is no request.");
}
EOF

cat > 'src/Shop.Api/ShopDbContext.cs' <<'EOF'
using Microsoft.EntityFrameworkCore;
using Shop.Api.Products;

namespace Shop.Api;

public sealed class ShopDbContext(DbContextOptions<ShopDbContext> options, ICurrentTenant tenant) : DbContext(options)
{
    public DbSet<Product> Products => Set<Product>();
    public DbSet<PriceChange> PriceChanges => Set<PriceChange>();

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        modelBuilder.Entity<Product>(product =>
        {
            product.HasIndex(p => new { p.TenantId, p.Slug }).IsUnique();
            product.Property(p => p.Price).HasPrecision(19, 4);
            product.HasMany(p => p.Images).WithOne();
            product.HasMany(p => p.Reviews).WithOne();
            product.HasQueryFilter(p => p.TenantId == tenant.Id);
        });
        modelBuilder.Entity<PriceChange>().Property(c => c.Price).HasPrecision(19, 4);
    }
}
EOF

cat > 'src/Shop.Api/Products/Product.cs' <<'EOF'
namespace Shop.Api.Products;

public sealed class Product
{
    public Guid Id { get; init; }
    public required string TenantId { get; init; }
    public required string Slug { get; init; }
    public required string Name { get; set; }
    public required string Description { get; set; }
    public decimal Price { get; set; }
    public List<ProductImage> Images { get; init; } = [];
    public List<Review> Reviews { get; init; } = [];
}

public sealed class ProductImage
{
    public Guid Id { get; init; }
    public required string Url { get; init; }
}

public sealed class Review
{
    public Guid Id { get; init; }
    public int Stars { get; init; }
}

public sealed class PriceChange
{
    public Guid Id { get; init; }
    public Guid ProductId { get; init; }
    public decimal Price { get; init; }
    public DateTimeOffset ChangedAt { get; init; }
}
EOF

cat > 'src/Shop.Api/Products/ProductPages.cs' <<'EOF'
using Microsoft.EntityFrameworkCore;

namespace Shop.Api.Products;

public sealed record ProductPage(
    Guid Id, string Name, string Description, decimal Price, IReadOnlyList<string> ImageUrls, int ReviewCount, double Stars);

public sealed class ProductPages(ShopDbContext db)
{
    public async Task<ProductPage?> GetAsync(string slug, CancellationToken ct) =>
        await db.Products.AsNoTracking()
            .Where(p => p.Slug == slug)
            .Select(p => new ProductPage(
                p.Id,
                p.Name,
                p.Description,
                p.Price,
                p.Images.Select(i => i.Url).ToList(),
                p.Reviews.Count,
                p.Reviews.Average(r => (double?)r.Stars) ?? 0))
            .SingleOrDefaultAsync(ct);
}
EOF

cat > 'src/Shop.Api/Products/UpdateProduct.cs' <<'EOF'
using Microsoft.EntityFrameworkCore;

namespace Shop.Api.Products;

public sealed record UpdateProduct(string Name, string Description, decimal Price);

public sealed class UpdateProductHandler(ShopDbContext db)
{
    public async Task<bool> HandleAsync(Guid id, UpdateProduct command, CancellationToken ct)
    {
        await using var transaction = await db.Database.BeginTransactionAsync(ct);
        var product = await db.Products.SingleOrDefaultAsync(p => p.Id == id, ct);
        if (product is null) return false;

        product.Name = command.Name;
        product.Description = command.Description;
        product.Price = command.Price;
        await db.SaveChangesAsync(ct);

        db.PriceChanges.Add(new PriceChange { ProductId = id, Price = command.Price, ChangedAt = DateTimeOffset.UtcNow });
        await db.SaveChangesAsync(ct);

        await transaction.CommitAsync(ct);
        return true;
    }
}
EOF
