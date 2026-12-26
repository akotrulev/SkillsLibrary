using Microsoft.Extensions.DependencyInjection;

namespace Samples.Tenancy;

public sealed class SupplierArchiving(IServiceScopeFactory scopes)
{
    public async Task HandleAsync(SupplierClosed message, CancellationToken ct)
    {
        await using var scope = scopes.CreateAsyncScope();
        scope.ServiceProvider.GetRequiredService<CallerScope>().Set(new Caller(message.TenantId, "job:supplier-archiving"));
        await scope.ServiceProvider.GetRequiredService<SupplierWriter>().ArchiveAsync(message.SupplierId, ct);
    }
}
