using Microsoft.EntityFrameworkCore;
using Npgsql;
using NpgsqlTypes;

namespace Samples.Queries;

public sealed class PaymentImport(IDbContextFactory<BillingDbContext> contexts)
{
    public async Task<ulong> LoadAsync(IEnumerable<Payment> payments, CancellationToken ct)
    {
        await using var db = await contexts.CreateDbContextAsync(ct);
        await db.Database.OpenConnectionAsync(ct);
        var connection = (NpgsqlConnection)db.Database.GetDbConnection();

        await using var writer = await connection.BeginBinaryImportAsync(
            "COPY payments (id, customer_id, reference, currency, amount_minor, due_at, status) FROM STDIN (FORMAT BINARY)",
            ct);
        foreach (var payment in payments)
        {
            await writer.StartRowAsync(ct);
            await writer.WriteAsync(payment.Id, NpgsqlDbType.Uuid, ct);
            await writer.WriteAsync(payment.CustomerId, NpgsqlDbType.Uuid, ct);
            await writer.WriteAsync(payment.Reference, NpgsqlDbType.Varchar, ct);
            await writer.WriteAsync(payment.Currency, NpgsqlDbType.Varchar, ct);
            await writer.WriteAsync(payment.AmountMinor, NpgsqlDbType.Bigint, ct);
            await writer.WriteAsync(payment.DueAt, NpgsqlDbType.TimestampTz, ct);
            await writer.WriteAsync(payment.Status.ToString(), NpgsqlDbType.Varchar, ct);
        }
        return await writer.CompleteAsync(ct);
    }
}
