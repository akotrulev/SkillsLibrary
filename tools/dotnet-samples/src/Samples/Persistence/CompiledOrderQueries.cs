using Microsoft.EntityFrameworkCore;

namespace Samples.Persistence;

public static class CompiledOrderQueries
{
    public static readonly Func<OrdersDbContext, Guid, CancellationToken, Task<OrderStatus?>> StatusById =
        EF.CompileAsyncQuery((OrdersDbContext db, Guid id, CancellationToken ct) =>
            db.Orders.Where(o => o.Id == id).Select(o => (OrderStatus?)o.Status).FirstOrDefault());
}
