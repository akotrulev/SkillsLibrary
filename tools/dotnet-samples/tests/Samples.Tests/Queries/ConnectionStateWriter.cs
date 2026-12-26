using System.Data;
using Npgsql;

namespace Samples.Tests.Queries;

public sealed class ConnectionStateWriter(NpgsqlConnection connection) : StringWriter
{
    public List<ConnectionState> States { get; } = [];

    public override Task WriteLineAsync(string? value)
    {
        States.Add(connection.FullState);
        return base.WriteLineAsync(value);
    }
}
