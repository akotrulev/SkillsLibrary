using Microsoft.Extensions.Logging;

namespace Samples.Patterns;

public sealed class LoggingHandler<TCommand, TResult>(
    ICommandHandler<TCommand, TResult> inner, ILogger<LoggingHandler<TCommand, TResult>> log)
    : ICommandHandler<TCommand, TResult>
{
    public async Task<TResult> HandleAsync(TCommand command, CancellationToken ct)
    {
        var result = await inner.HandleAsync(command, ct);
        log.LogInformation("Handled {Command}", typeof(TCommand).Name);
        return result;
    }
}
