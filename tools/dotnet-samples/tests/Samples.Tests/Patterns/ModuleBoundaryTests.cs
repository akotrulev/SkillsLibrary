using ArchUnitNET.Domain;
using ArchUnitNET.Loader;
using ArchUnitNET.NUnit;
using Shop.Modules.Orders;
using static ArchUnitNET.Fluent.ArchRuleDefinition;

namespace Samples.Tests.Patterns;

public sealed class ModuleBoundaryTests
{
    private static readonly Architecture Architecture =
        new ArchLoader().LoadAssemblies(typeof(IOrdersApi).Assembly).Build();

    [TestCase("Billing", "Orders")]
    [TestCase("Orders", "Billing")]
    public void Should_NotDependOnInternals_When_ModuleCallsAnotherModule(string caller, string owner)
    {
        var callerTypes = Types().That().ResideInNamespaceMatching($@"^Shop\.Modules\.{caller}(\.|$)");
        var ownerInternals = Types().That().ResideInNamespaceMatching($@"^Shop\.Modules\.{owner}\.Internal(\.|$)");

        Types().That().Are(callerTypes).Should().NotDependOnAny(ownerInternals)
            .Because($"{caller} may use {owner} only through its public API")
            .Check(Architecture);
    }
}
