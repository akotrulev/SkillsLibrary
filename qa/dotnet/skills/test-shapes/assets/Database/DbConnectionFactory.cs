using Example.ApiTests.Configuration;
using Npgsql;

namespace Example.ApiTests.Database;

public sealed class DbConnectionFactory : IAsyncDisposable
{
    private readonly NpgsqlDataSource _dataSource = NpgsqlDataSource.Create(Env.DatabaseConnectionString);

    public async Task<NpgsqlConnection> OpenAsync() => await _dataSource.OpenConnectionAsync();

    public ValueTask DisposeAsync() => _dataSource.DisposeAsync();
}
