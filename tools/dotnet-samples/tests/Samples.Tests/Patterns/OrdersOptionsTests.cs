using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;
using Samples.Patterns;

namespace Samples.Tests.Patterns;

public sealed class OrdersOptionsTests
{
    [TestCase("help@example.com", "0")]
    [TestCase("", "10")]
    [TestCase(null, "10")]
    public void Should_RefuseTheOptions_When_AValueIsInvalid(string? supportEmail, string maxLines)
    {
        using var provider = NewProvider(supportEmail, maxLines);

        Assert.Throws<OptionsValidationException>(() => provider.GetRequiredService<IStartupValidator>().Validate());
    }

    [Test]
    public void Should_BindTheOptions_When_TheyAreValid()
    {
        using var provider = NewProvider("help@example.com", "10");

        var options = provider.GetRequiredService<IOptions<OrdersOptions>>().Value;

        Assert.That((options.SupportEmail, options.MaxLines), Is.EqualTo(("help@example.com", 10)));
    }

    private static ServiceProvider NewProvider(string? supportEmail, string maxLines) =>
        new ServiceCollection()
            .AddSingleton<IConfiguration>(new ConfigurationManager
            {
                ["Orders:SupportEmail"] = supportEmail,
                ["Orders:MaxLines"] = maxLines,
            })
            .AddOrdersOptions()
            .BuildServiceProvider();
}
