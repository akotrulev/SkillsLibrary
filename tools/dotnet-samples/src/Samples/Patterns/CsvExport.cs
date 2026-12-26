using System.Text;

namespace Samples.Patterns;

public sealed class CsvExport(Stream destination, TimeProvider clock)
{
    public async Task WriteHeaderAsync(CancellationToken ct)
    {
        var header = $"exported_at,{clock.GetUtcNow():O}\n";
        await destination.WriteAsync(Encoding.UTF8.GetBytes(header), ct);
    }
}
