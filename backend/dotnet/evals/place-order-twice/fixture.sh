#!/usr/bin/env bash
set -euo pipefail

mkdir -p 'src/Shop.Api' 'src/Shop.Api/Orders' 'src/Shop.Api/Payments'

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
  "ConnectionStrings": { "Shop": "Host=localhost;Database=shop;Username=shop" },
  "Payments": { "BaseUrl": "https://payments.example" }
}
EOF

cat > 'src/Shop.Api/Program.cs' <<'EOF'
using Microsoft.EntityFrameworkCore;
using Shop.Api;
using Shop.Api.Orders;
using Shop.Api.Payments;

var builder = WebApplication.CreateBuilder(args);
builder.Services.AddDbContext<ShopDbContext>(options =>
    options.UseNpgsql(builder.Configuration.GetConnectionString("Shop")));
builder.Services.AddPayments(new Uri(builder.Configuration["Payments:BaseUrl"]!));
builder.Services.AddSingleton(TimeProvider.System);
builder.Services.AddScoped<PlaceOrderHandler>();

var app = builder.Build();
app.MapPost("/orders", PlaceOrderEndpoint.HandleAsync);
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
        modelBuilder.Entity<Order>(order =>
        {
            order.ToTable("orders");
            order.HasKey(o => o.Id);
            order.Property(o => o.Amount).HasPrecision(19, 4);
            order.HasIndex(o => new { o.CustomerId, o.PlacedAt });
        });
}
EOF

cat > 'src/Shop.Api/Orders/Order.cs' <<'EOF'
namespace Shop.Api.Orders;

public sealed class Order
{
    public Guid Id { get; init; }
    public Guid CustomerId { get; init; }
    public Guid ProductId { get; init; }
    public int Quantity { get; init; }
    public decimal Amount { get; init; }
    public DateTimeOffset PlacedAt { get; init; }
    public string? PaymentReference { get; set; }
}
EOF

cat > 'src/Shop.Api/Orders/PlaceOrder.cs' <<'EOF'
using Shop.Api.Payments;

namespace Shop.Api.Orders;

public sealed record PlaceOrder(Guid CustomerId, Guid ProductId, int Quantity, decimal Amount);

public static class PlaceOrderEndpoint
{
    public static async Task<IResult> HandleAsync(PlaceOrder command, PlaceOrderHandler handler, CancellationToken ct)
    {
        var id = await handler.HandleAsync(command, ct);
        return Results.Created($"/orders/{id}", new { id });
    }
}

public sealed class PlaceOrderHandler(ShopDbContext db, PaymentClient payments, TimeProvider clock)
{
    public async Task<Guid> HandleAsync(PlaceOrder command, CancellationToken ct)
    {
        var order = new Order
        {
            Id = Guid.CreateVersion7(),
            CustomerId = command.CustomerId,
            ProductId = command.ProductId,
            Quantity = command.Quantity,
            Amount = command.Amount,
            PlacedAt = clock.GetUtcNow(),
        };
        db.Orders.Add(order);
        await db.SaveChangesAsync(ct);

        order.PaymentReference = await payments.ChargeAsync(order.Id, order.Amount, ct);
        await db.SaveChangesAsync(ct);
        return order.Id;
    }
}
EOF

cat > 'src/Shop.Api/Payments/PaymentClient.cs' <<'EOF'
namespace Shop.Api.Payments;

public static class PaymentRegistration
{
    public static IServiceCollection AddPayments(this IServiceCollection services, Uri baseUrl)
    {
        services.AddHttpClient<PaymentClient>(client => client.BaseAddress = baseUrl);
        return services;
    }
}

public sealed record Charge(string Reference);

public sealed class PaymentClient(HttpClient http)
{
    public async Task<string> ChargeAsync(Guid orderId, decimal amount, CancellationToken ct)
    {
        using var response = await http.PostAsJsonAsync("/charges", new { orderId, amount }, ct);
        response.EnsureSuccessStatusCode();
        var charge = await response.Content.ReadFromJsonAsync<Charge>(ct);
        return charge?.Reference ?? throw new InvalidOperationException("The provider sent no reference.");
    }
}
EOF
