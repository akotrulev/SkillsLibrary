using System.Collections.Frozen;

namespace Samples.Tenancy;

public static class AuditFields
{
    public const string NotRecorded = "not recorded";

    /// <summary>The log says that these changed, never from what to what.</summary>
    public static readonly FrozenSet<string> Never = new[] { nameof(Supplier.Iban) }.ToFrozenSet();
}
