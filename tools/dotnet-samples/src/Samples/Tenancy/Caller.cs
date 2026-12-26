namespace Samples.Tenancy;

public sealed record Caller(Guid TenantId, string Actor);
