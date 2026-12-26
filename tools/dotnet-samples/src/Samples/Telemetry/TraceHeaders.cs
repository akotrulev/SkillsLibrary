using System.Diagnostics;
using OpenTelemetry;
using OpenTelemetry.Context.Propagation;

namespace Samples.Telemetry;

public static class TraceHeaders
{
    public static void Write(IDictionary<string, string> headers) =>
        Propagators.DefaultTextMapPropagator.Inject(
            new PropagationContext(Activity.Current?.Context ?? default, Baggage.Current),
            headers,
            (carrier, name, value) => carrier[name] = value);

    public static ActivityContext Read(IReadOnlyDictionary<string, string> headers) =>
        Propagators.DefaultTextMapPropagator.Extract(
            default,
            headers,
            (carrier, name) => carrier.TryGetValue(name, out var value) ? [value] : []).ActivityContext;
}
