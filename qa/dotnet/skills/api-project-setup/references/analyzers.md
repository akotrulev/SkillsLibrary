# Analyzer set of a .NET test suite

How to wire the rows of the qa-dotnet rule file `analyzers.md`. Built in a scratch project on 2026-12-26 (SDK 10.0.405,
NUnit 4, `StyleCop.Analyzers` 1.3.180): a client, DTO, builder, page object and test in the house style build clean, and one file that breaks every row fails with
each id of the table, `var` included.

## Where the files go

The suite gets its own `.editorconfig`, `Directory.Build.props` and `BannedSymbols.txt` in the folder above its projects
(`tests/`), so the `var` and StyleCop rows do not reach the application.

- A repository that holds only the suite has them in its root, with `root = true` as the first line of `.editorconfig`.
- `.editorconfig` files merge up the tree until one says `root = true`: leave `root` out of the suite's file when the
  repository has one.
- MSBuild imports only the nearest `Directory.Build.props`. When the repository root has one, the suite's file imports it
  first: `<Import Project="$([MSBuild]::GetPathOfFileAbove('Directory.Build.props', '$(MSBuildThisFileDirectory)../'))" />`.

## `Directory.Build.props`

```xml
<Project>
  <PropertyGroup>
    <Nullable>enable</Nullable>
    <TreatWarningsAsErrors>true</TreatWarningsAsErrors>
    <EnforceCodeStyleInBuild>true</EnforceCodeStyleInBuild>
    <NoWarn>$(NoWarn);SA0001</NoWarn>
  </PropertyGroup>
  <ItemGroup>
    <PackageReference Include="StyleCop.Analyzers" PrivateAssets="all" />
    <PackageReference Include="Microsoft.CodeAnalysis.BannedApiAnalyzers" PrivateAssets="all" />
    <PackageReference Include="Microsoft.VisualStudio.Threading.Analyzers" PrivateAssets="all" />
    <PackageReference Include="NUnit.Analyzers" PrivateAssets="all" />
    <AdditionalFiles Include="$(MSBuildThisFileDirectory)BannedSymbols.txt" />
  </ItemGroup>
</Project>
```

Versions go in `Directory.Packages.props` (latest stable on 2026-12-26; read the package pages before pinning). Without these
four lines the restore fails with `NU1010`:

```xml
<ItemGroup>
  <PackageVersion Include="StyleCop.Analyzers" Version="1.3.180" />
  <PackageVersion Include="Microsoft.CodeAnalysis.BannedApiAnalyzers" Version="5.6.0" />
  <PackageVersion Include="Microsoft.VisualStudio.Threading.Analyzers" Version="18.13.4" />
  <PackageVersion Include="NUnit.Analyzers" Version="4.16.0" />
</ItemGroup>
```

**Which StyleCop.** 1.3.180 (2026-11-10) is the first stable release since 1.1.118 and reads C# 8 to 15. Before it, only the
1.2 betas read records and file-scoped namespaces: a suite still pinned to one moves to 1.3.180. The 1.4 betas add rules
between builds, so they are not pinned.

## `.editorconfig`

```ini
[*.cs]
csharp_style_var_for_built_in_types = false:error
csharp_style_var_when_type_is_apparent = false:error
csharp_style_var_elsewhere = false:error
dotnet_diagnostic.IDE0008.severity = error

dotnet_diagnostic.RS0030.severity = error
dotnet_diagnostic.VSTHRD002.severity = error
dotnet_diagnostic.VSTHRD103.severity = error
dotnet_diagnostic.VSTHRD100.severity = error
dotnet_diagnostic.VSTHRD110.severity = error
dotnet_diagnostic.NUnit1012.severity = error
dotnet_diagnostic.CS4014.severity = error
dotnet_diagnostic.CA1031.severity = error

# The Async suffix would flag every Should_X test that returns a Task
dotnet_diagnostic.VSTHRD200.severity = suggestion
# Test names hold underscores
dotnet_diagnostic.CA1707.severity = none

csharp_using_directive_placement = outside_namespace

# No doc comments or file headers: the comment rule. SA1649 (file named after its type) stays on
dotnet_analyzer_diagnostic.category-StyleCop.CSharp.DocumentationRules.severity = none
dotnet_diagnostic.SA1649.severity = error
# No this. prefix: the underscore already marks a field
dotnet_diagnostic.SA1101.severity = none
# Private fields are _camelCase
dotnet_diagnostic.SA1309.severity = none
```

- `IDE0008` reports on build only with `EnforceCodeStyleInBuild`; without it the same file builds with `var` in it. The
  three options say what is preferred, and all three must be `false`. The `:error` suffix counts on build from the .NET 9
  SDK; the `dotnet_diagnostic` line covers an older one.
- StyleCop needs no `stylecop.json`: every setting can be set in `.editorconfig`, which its documentation recommends. Where a
  project has both, `stylecop.json` wins.
- `SA0001` (XML comment analysis is off) cannot be switched off in `.editorconfig`, so it is in `NoWarn`.
- StyleCop's naming rules do not look at underscores in a method name. A project with its own `IDE1006` naming rules
  leaves test methods out of them.

## `BannedSymbols.txt`

```
M:System.Threading.Thread.Sleep(System.Int32);Wait on a condition
M:System.Threading.Thread.Sleep(System.TimeSpan);Wait on a condition
M:System.Threading.Tasks.Task.Delay(System.Int32);Wait on a condition
M:System.Threading.Tasks.Task.Delay(System.Int32,System.Threading.CancellationToken);Wait on a condition
M:System.Threading.Tasks.Task.Delay(System.TimeSpan);Wait on a condition
M:System.Threading.Tasks.Task.Delay(System.TimeSpan,System.Threading.CancellationToken);Wait on a condition
M:System.Threading.Tasks.Task.Delay(System.TimeSpan,System.TimeProvider);Wait on a condition
M:System.Threading.Tasks.Task.Delay(System.TimeSpan,System.TimeProvider,System.Threading.CancellationToken);Wait on a condition
M:Microsoft.Playwright.IPage.WaitForTimeoutAsync(System.Single);Wait on a condition
M:Microsoft.Playwright.IFrame.WaitForTimeoutAsync(System.Single);Wait on a condition
T:NUnit.Framework.Legacy.ClassicAssert;Use Assert.That with a constraint
T:NUnit.Framework.Legacy.StringAssert;Use Assert.That with a constraint
T:NUnit.Framework.Legacy.CollectionAssert;Use Assert.That with a constraint
T:NUnit.Framework.Legacy.FileAssert;Use Assert.That with a constraint
T:NUnit.Framework.Legacy.DirectoryAssert;Use Assert.That with a constraint
T:FluentAssertions.AssertionExtensions;Use Assert.That with a constraint
T:NUnit.Framework.OrderAttribute;A test runs alone and in any order
T:NUnit.Framework.RetryAttribute;Fix the test; a documented hotspot suppresses this with its reason
N:Newtonsoft.Json;Use System.Text.Json
```

Each `RS0030` rule is one line of the file.

- A line whose package the project does not reference (Playwright, FluentAssertions, Newtonsoft.Json) is ignored without a
  warning, so one file serves every suite project.
- A `M:Type.Member` line with no parameter list matches the parameterless overload only, so each overload is its own line.

## Exceptions that carry a reason

A suppression is a `[SuppressMessage]` with its `Justification`:

- `RS0030`: the server-dictated poll interval of a device-code flow (`Task.Delay` in the token provider), and a documented
  `[Retry(2)]` hotspot.
- `CA1031`: a probe, seeder or teardown registry that must catch broadly. It logs what it caught and never swallows it.

## What else to know

- The `Class1.cs` or `UnitTest1.cs` of `dotnet new` does not pass (`SA1505`, `SA1508`): delete it with the project's first file.
- In an async method a blocking `.Result` or `.Wait()` is reported as `VSTHRD103`, elsewhere as `VSTHRD002`: both are on.
- Roslyn skips generated code for `VSTHRD002`, `VSTHRD100` and `CA1031` (a file with an `<auto-generated>` header, such as the
  Reqnroll `*.feature.cs` beside each feature), but not for `RS0030`, which reports there at the `.editorconfig` severity. A
  Reqnroll project built clean under these severities in a scratch project, before StyleCop and `IDE0008` were added.
- `Allure.NUnit` depends on `Newtonsoft.Json`, so the package stays restored. The row bans its use in source.
- No stock analyzer detects these, so a review does: a branch, loop or `try` in a test body, an empty `catch` of a named type,
  one behaviour per test, one expected value per assertion, intent-named page objects, static mutable state, a skip
  without a reason, a name over 70 characters.
