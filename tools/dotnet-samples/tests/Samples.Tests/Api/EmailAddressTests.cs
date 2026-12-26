using System.Text.Json;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Samples.Api;
using Samples.Telemetry;
using Samples.Tests.Telemetry;
using Serilog.Core;

namespace Samples.Tests.Api;

public sealed class EmailAddressTests
{
    private static readonly EmailAddress Email = new("ada@example.com");

    [TestCase("Invited {Email}")]
    [TestCase("Invited {@Email}")]
    public void Should_KeepTheAddressOut_When_ItIsLogged(string template)
    {
        var captured = new CapturedLines();
        var builder = Host.CreateEmptyApplicationBuilder(new HostApplicationBuilderSettings());
        builder.Configuration["OTEL_EXPORTER_OTLP_ENDPOINT"] = "http://127.0.0.1:1";
        builder.Services.AddSingleton<ILogEventSink>(captured);
        builder.AddStructuredLogging();
        using var host = builder.Build();

#pragma warning disable CA2254 // The two templates are the cases of this test.
        host.Services.GetRequiredService<ILogger<EmailAddressTests>>().LogInformation(template, Email);
#pragma warning restore CA2254

        Assert.That(captured.JsonLines.Single().ToString(), Does.Contain("Invited").And.Not.Contain("ada"));
    }

    [Test]
    public void Should_KeepTheAddressOut_When_ItIsFormattedOrSerialized() =>
        Assert.That(($"{Email}", JsonSerializer.Serialize(Email)), Is.EqualTo(("[email]", "{}")));

    [Test]
    public void Should_GiveTheAddress_When_ItIsAskedFor() => Assert.That(Email.Reveal(), Is.EqualTo("ada@example.com"));
}
