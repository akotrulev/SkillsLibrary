using System.Text.Json;
using Microsoft.Extensions.Logging;
using Samples.Queries;

namespace Samples.Performance;

public sealed class PaymentFeed(ILogger<PaymentFeed> logger)
{
    private static readonly ReadOnlyMemory<byte> NewLine = "\n"u8.ToArray();

    public async Task WriteAsync(IReadOnlyList<PaymentItem> payments, Stream output, CancellationToken ct)
    {
        foreach (var payment in payments)
        {
            await JsonSerializer.SerializeAsync(output, payment, FeedJson.Default.PaymentItem, ct);
            await output.WriteAsync(NewLine, ct);
            logger.PaymentWritten(payment.Id);
        }
    }
}
