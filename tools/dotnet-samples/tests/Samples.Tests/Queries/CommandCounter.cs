using System.Data.Common;
using Microsoft.EntityFrameworkCore.Diagnostics;

namespace Samples.Tests.Queries;

public sealed class CommandCounter : DbCommandInterceptor
{
    public int Commands { get; private set; }

    public override ValueTask<InterceptionResult<DbDataReader>> ReaderExecutingAsync(
        DbCommand command, CommandEventData eventData, InterceptionResult<DbDataReader> result, CancellationToken cancellationToken = default)
    {
        Commands++;
        return ValueTask.FromResult(result);
    }
}
