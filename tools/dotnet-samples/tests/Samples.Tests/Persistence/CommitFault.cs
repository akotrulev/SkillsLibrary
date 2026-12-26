using System.Data.Common;
using Microsoft.EntityFrameworkCore.Diagnostics;
using Npgsql;

namespace Samples.Tests.Persistence;

public sealed class CommitFault : DbTransactionInterceptor
{
    public int Commits { get; private set; }

    public override ValueTask<InterceptionResult> TransactionCommittingAsync(
        DbTransaction transaction, TransactionEventData eventData, InterceptionResult result, CancellationToken cancellationToken = default)
    {
        Commits++;
        return Commits == 1
            ? throw new NpgsqlException("The connection dropped before the commit.", new TimeoutException())
            : ValueTask.FromResult(result);
    }
}
