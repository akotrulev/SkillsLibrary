namespace Samples.Concurrency;

/// <summary>Completes only when the broker has confirmed the message, and throws when it has not.</summary>
public interface IMessagePublisher
{
    Task PublishAsync(BusMessage message, CancellationToken ct);
}
