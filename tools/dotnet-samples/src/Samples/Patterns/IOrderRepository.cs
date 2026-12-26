using Samples.Persistence;

namespace Samples.Patterns;

public interface IOrderRepository
{
    Task<Order?> FindAsync(Guid id, CancellationToken ct);
    Task<IReadOnlyList<Order>> RecentAsync(Guid customerId, int take, CancellationToken ct);
    void Add(Order order);
    Task SaveAsync(CancellationToken ct);
}
