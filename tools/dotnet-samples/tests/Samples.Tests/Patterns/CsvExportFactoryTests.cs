using System.Text;
using Microsoft.Extensions.Time.Testing;
using Samples.Patterns;

namespace Samples.Tests.Patterns;

public sealed class CsvExportFactoryTests
{
    [Test]
    public async Task Should_StampTheExport_When_TheHeaderIsWritten()
    {
        using var destination = new MemoryStream();
        var clock = new FakeTimeProvider(new DateTimeOffset(2026, 12, 1, 12, 0, 0, TimeSpan.Zero));

        await new CsvExportFactory(clock).Create(destination).WriteHeaderAsync(CancellationToken.None);

        Assert.That(
            Encoding.UTF8.GetString(destination.ToArray()),
            Is.EqualTo("exported_at,2026-12-01T12:00:00.0000000+00:00\n"));
    }
}
