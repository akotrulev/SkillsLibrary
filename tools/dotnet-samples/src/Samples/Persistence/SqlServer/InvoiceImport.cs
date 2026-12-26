using System.Data.Common;
using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;

namespace Samples.Persistence.SqlServer;

public sealed class InvoiceImport(InvoicesDbContext db)
{
    public async Task LoadAsync(DbDataReader rows, CancellationToken ct)
    {
        await using var connection = new SqlConnection(db.Database.GetConnectionString());
        await connection.OpenAsync(ct);
        using var copy = new SqlBulkCopy(
            connection, SqlBulkCopyOptions.CheckConstraints | SqlBulkCopyOptions.UseInternalTransaction, null);
        copy.DestinationTableName = "invoices";
        copy.ColumnMappings.Add("id", "id");
        copy.ColumnMappings.Add("customer_id", "customer_id");
        copy.ColumnMappings.Add("issued_at", "issued_at");
        await copy.WriteToServerAsync(rows, ct);
    }
}
