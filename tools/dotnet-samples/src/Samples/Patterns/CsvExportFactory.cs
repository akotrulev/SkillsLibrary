namespace Samples.Patterns;

public sealed class CsvExportFactory(TimeProvider clock)
{
    public CsvExport Create(Stream destination) => new(destination, clock);
}
