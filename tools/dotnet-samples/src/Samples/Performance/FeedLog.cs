using Microsoft.Extensions.Logging;

namespace Samples.Performance;

public static partial class FeedLog
{
    [LoggerMessage(Level = LogLevel.Debug, Message = "Payment {PaymentId} written to the feed")]
    public static partial void PaymentWritten(this ILogger logger, Guid paymentId);
}
