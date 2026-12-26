namespace Samples.Concurrency;

public sealed record BusMessage(Guid Id, string Type, string Payload, IReadOnlyDictionary<string, string> Headers);
