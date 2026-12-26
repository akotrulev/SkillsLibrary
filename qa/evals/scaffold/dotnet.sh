#!/usr/bin/env bash
source "$(dirname "${BASH_SOURCE[0]}")/common.sh"

SHAPES="$LIBRARY/qa/dotnet/skills/test-shapes/assets"
SUITE="tests/ApiTests"

copy_shapes() {
  local file
  for file in "$@"; do
    mkdir -p "$SUITE/$(dirname "$file")"
    cp "$SHAPES/$file" "$SUITE/$file"
  done
}

create_dotnet_suite() {
  local analyzers="$LIBRARY/qa/dotnet/skills/api-project-setup/references/analyzers.md"
  mkdir -p "$SUITE"
  cp "$SHAPES/Directory.Packages.props" tests/
  fence "$analyzers" '<TreatWarningsAsErrors>' > tests/Directory.Build.props
  fence "$analyzers" 'csharp_style_var_elsewhere' > tests/.editorconfig
  fence "$analyzers" 'M:System.Threading.Thread.Sleep' > tests/BannedSymbols.txt
  cat > "$SUITE/ApiTests.csproj" <<'PROJECT'
<Project Sdk="Microsoft.NET.Sdk">
  <PropertyGroup>
    <TargetFramework>net10.0</TargetFramework>
    <Nullable>enable</Nullable>
    <ImplicitUsings>enable</ImplicitUsings>
    <IsPackable>false</IsPackable>
    <RootNamespace>Example.ApiTests</RootNamespace>
  </PropertyGroup>
  <ItemGroup>
    <PackageReference Include="Microsoft.NET.Test.Sdk" />
    <PackageReference Include="NUnit" />
    <PackageReference Include="NUnit3TestAdapter" />
    <PackageReference Include="RestSharp" />
    <PackageReference Include="Allure.NUnit" />
  </ItemGroup>
</Project>
PROJECT
  copy_shapes Configuration/Env.cs Clients/{BaseApiClient,TokenProvider}.cs Models/{ProblemDto,TokenDto}.cs \
    Support/{BaseApiTest,TeardownRegistry}.cs
}
