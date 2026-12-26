namespace Samples.Tenancy;

public interface ITenantOwned
{
    Guid TenantId { get; }
}
