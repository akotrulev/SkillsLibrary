using Allure.NUnit;
using NUnit.Framework;

namespace Example.ApiTests.Support;

[AllureNUnit]
[Parallelizable(ParallelScope.Self)]
public abstract class BaseApiTest
{
    protected TeardownRegistry Cleanup { get; } = new();

    [TearDown]
    public Task DeleteTestData() => Cleanup.RunAsync();
}
