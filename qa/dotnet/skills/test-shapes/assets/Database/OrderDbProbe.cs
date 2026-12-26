using Dapper;
using Npgsql;

namespace Example.ApiTests.Database;

public sealed class OrderDbProbe(DbConnectionFactory connections)
{
    private const string IsKeptAsDeletedSql =
        """
        SELECT EXISTS (
            SELECT 1
            FROM   orders
            WHERE  id = @orderId
              AND  deleted_at IS NOT NULL)
        """;

    public async Task<bool> IsKeptAsDeletedAsync(Guid orderId)
    {
        await using NpgsqlConnection connection = await connections.OpenAsync();
        return await connection.ExecuteScalarAsync<bool>(IsKeptAsDeletedSql, new { orderId });
    }
}
