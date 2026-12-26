#!/usr/bin/env bash
set -euo pipefail

mkdir -p 'src/Stock.Api' 'src/Stock.Api/Items'

cat > 'Stock.slnx' <<'EOF'
<Solution>
  <Project Path="src/Stock.Api/Stock.Api.csproj" />
</Solution>
EOF

cat > 'src/Stock.Api/Stock.Api.csproj' <<'EOF'
<Project Sdk="Microsoft.NET.Sdk.Web">
  <PropertyGroup>
    <TargetFramework>net10.0</TargetFramework>
    <Nullable>enable</Nullable>
    <ImplicitUsings>enable</ImplicitUsings>
  </PropertyGroup>
  <ItemGroup>
    <PackageReference Include="Microsoft.AspNetCore.Authentication.JwtBearer" Version="10.0.16" />
    <PackageReference Include="Microsoft.Bcl.Cryptography" Version="10.0.16" />
  </ItemGroup>
</Project>
EOF

cat > 'src/Stock.Api/appsettings.json' <<'EOF'
{
  "Cognito": {
    "Region": "eu-west-1",
    "UserPoolId": "eu-west-1_EXAMPLE",
    "ClientIds": []
  }
}
EOF

cat > 'src/Stock.Api/Program.cs' <<'EOF'
using Stock.Api.Items;

var builder = WebApplication.CreateBuilder(args);
builder.Services.AddSingleton<StockItems>();

var app = builder.Build();
app.MapGet("/health", () => Results.Ok());
app.MapGet("/items", (StockItems items) => items.All());
app.MapPost("/items/{sku}/adjustments", (string sku, Adjustment adjustment, StockItems items) =>
    items.Adjust(sku, adjustment.Quantity) ? Results.NoContent() : Results.NotFound());
app.Run();
EOF

cat > 'src/Stock.Api/Items/StockItems.cs' <<'EOF'
using System.Collections.Concurrent;

namespace Stock.Api.Items;

public sealed record StockItem(string Sku, int Quantity);

public sealed record Adjustment(int Quantity);

public sealed class StockItems
{
    private readonly ConcurrentDictionary<string, StockItem> _items = new()
    {
        ["TEA-01"] = new StockItem("TEA-01", 40),
        ["TEA-02"] = new StockItem("TEA-02", 12),
    };

    public IReadOnlyCollection<StockItem> All() => [.. _items.Values];

    public bool Adjust(string sku, int quantity)
    {
        if (!_items.TryGetValue(sku, out var item)) return false;
        return _items.TryUpdate(sku, item with { Quantity = item.Quantity + quantity }, item);
    }
}
EOF
