using System.Data.Common;
using Microsoft.EntityFrameworkCore.Diagnostics;

namespace Samples.Tenancy;

public sealed class TenantConnection(CallerScope scope) : DbConnectionInterceptor
{
    public override void ConnectionOpened(DbConnection connection, ConnectionEndEventData eventData)
    {
        if (!scope.IsSet) return;
        using var command = SetTenant(connection);
        command.ExecuteNonQuery();
    }

    public override async Task ConnectionOpenedAsync(
        DbConnection connection, ConnectionEndEventData eventData, CancellationToken cancellationToken = default)
    {
        if (!scope.IsSet) return;
        await using var command = SetTenant(connection);
        await command.ExecuteNonQueryAsync(cancellationToken);
    }

    private DbCommand SetTenant(DbConnection connection)
    {
        var command = connection.CreateCommand();
        command.CommandText = "SELECT set_config('app.tenant_id', @tenant, false)";
        var tenant = command.CreateParameter();
        tenant.ParameterName = "tenant";
        tenant.Value = scope.Caller.TenantId.ToString();
        command.Parameters.Add(tenant);
        return command;
    }
}
