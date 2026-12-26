using System.Data.Common;
using Microsoft.EntityFrameworkCore.Diagnostics;

namespace Samples.Tests.Concurrency;

internal sealed class MeetBeforeCommand(int parties) : DbCommandInterceptor
{
    private readonly Rendezvous _meeting = new(parties);

    public override async ValueTask<InterceptionResult<DbDataReader>> ReaderExecutingAsync(
        DbCommand command, CommandEventData eventData, InterceptionResult<DbDataReader> result, CancellationToken cancellationToken = default)
    {
        await _meeting.ArriveAsync(cancellationToken);
        return result;
    }

    public override async ValueTask<InterceptionResult<int>> NonQueryExecutingAsync(
        DbCommand command, CommandEventData eventData, InterceptionResult<int> result, CancellationToken cancellationToken = default)
    {
        await _meeting.ArriveAsync(cancellationToken);
        return result;
    }
}
