using System.Data.Common;
using Microsoft.EntityFrameworkCore.Diagnostics;
using Npgsql;

namespace Samples.Tests.Queries;

public sealed class PlanCapture : DbCommandInterceptor
{
    private readonly List<string> _plans = [];

    public IReadOnlyList<string> Plans => _plans;

    public override async ValueTask<InterceptionResult<DbDataReader>> ReaderExecutingAsync(
        DbCommand command, CommandEventData eventData, InterceptionResult<DbDataReader> result, CancellationToken cancellationToken = default)
    {
        await using var explain = new NpgsqlCommand(
            "EXPLAIN (ANALYZE, BUFFERS) " + command.CommandText, (NpgsqlConnection)command.Connection!);
        explain.Parameters.AddRange(
            command.Parameters.Cast<NpgsqlParameter>().Select(parameter => parameter.Clone()).ToArray());
        await using var reader = await explain.ExecuteReaderAsync(cancellationToken);
        var lines = new List<string>();
        while (await reader.ReadAsync(cancellationToken)) lines.Add(reader.GetString(0));
        _plans.Add(string.Join(Environment.NewLine, lines));
        return result;
    }
}
