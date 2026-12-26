#!/usr/bin/env bash
set -euo pipefail

mkdir -p 'src/Shop.Domain' 'tests/Shop.Tests'

cat > 'Shop.slnx' <<'EOF'
<Solution>
  <Project Path="src/Shop.Domain/Shop.Domain.csproj" />
  <Project Path="tests/Shop.Tests/Shop.Tests.csproj" />
</Solution>
EOF

cat > 'src/Shop.Domain/Shop.Domain.csproj' <<'EOF'
<Project Sdk="Microsoft.NET.Sdk">
  <PropertyGroup>
    <TargetFramework>net10.0</TargetFramework>
    <Nullable>enable</Nullable>
    <ImplicitUsings>enable</ImplicitUsings>
  </PropertyGroup>
</Project>
EOF

cat > 'src/Shop.Domain/Order.cs' <<'EOF'
namespace Shop.Domain;

/// <summary>All amounts are in euros.</summary>
public sealed record Order(Guid Id, decimal ShippingCost, IReadOnlyList<OrderLine> Lines)
{
    public decimal Total => Lines.Sum(line => line.Amount) + ShippingCost;
}

public sealed record OrderLine(int Number, string Sku, int WeightGrams, decimal Amount);
EOF

cat > 'tests/Shop.Tests/Shop.Tests.csproj' <<'EOF'
<Project Sdk="Microsoft.NET.Sdk">
  <PropertyGroup>
    <TargetFramework>net10.0</TargetFramework>
    <Nullable>enable</Nullable>
    <ImplicitUsings>enable</ImplicitUsings>
  </PropertyGroup>
  <ItemGroup>
    <PackageReference Include="Microsoft.NET.Test.Sdk" Version="18.13.0" />
    <PackageReference Include="NUnit" Version="5.0.0" />
    <PackageReference Include="NUnit3TestAdapter" Version="6.4.0" />
  </ItemGroup>
  <ItemGroup>
    <ProjectReference Include="../../src/Shop.Domain/Shop.Domain.csproj" />
  </ItemGroup>
</Project>
EOF

cat > 'tests/Shop.Tests/OrderTests.cs' <<'EOF'
using NUnit.Framework;
using Shop.Domain;

namespace Shop.Tests;

public sealed class OrderTests
{
    [Test]
    public void Total_IncludesShipping()
    {
        var order = new Order(Guid.Empty, 4.95m, [new OrderLine(1, "TEA-01", 250, 12.50m)]);

        Assert.That(order.Total, Is.EqualTo(17.45m));
    }
}
EOF
