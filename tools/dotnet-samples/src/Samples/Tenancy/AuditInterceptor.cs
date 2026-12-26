using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.ChangeTracking;
using Microsoft.EntityFrameworkCore.Diagnostics;
using Microsoft.EntityFrameworkCore.Metadata;

namespace Samples.Tenancy;

public sealed class AuditInterceptor(CallerScope scope, TimeProvider clock) : SaveChangesInterceptor
{
    private readonly List<AuditEntry> _recorded = [];

    public override InterceptionResult<int> SavingChanges(DbContextEventData eventData, InterceptionResult<int> result)
    {
        Record(eventData.Context!);
        return result;
    }

    public override ValueTask<InterceptionResult<int>> SavingChangesAsync(
        DbContextEventData eventData, InterceptionResult<int> result, CancellationToken cancellationToken = default)
    {
        Record(eventData.Context!);
        return ValueTask.FromResult(result);
    }

    private void Record(DbContext db)
    {
        foreach (var earlier in _recorded) db.Entry(earlier).State = EntityState.Detached;
        _recorded.Clear();

        var now = clock.GetUtcNow();
        _recorded.AddRange(db.ChangeTracker.Entries()
            .Where(entry => entry.Entity is not AuditEntry
                && entry.State is EntityState.Added or EntityState.Modified or EntityState.Deleted)
            .Select(entry => AuditEntry.Of(
                scope.Caller, now, entry.State.ToString(), entry.Metadata.GetTableName()!, KeyOf(entry), ChangesOf(entry))));
        db.AddRange(_recorded);
    }

    private static string KeyOf(EntityEntry entry) =>
        string.Join(',', entry.Metadata.FindPrimaryKey()!.Properties.Select(key => entry.Property(key).CurrentValue));

    private static string ChangesOf(EntityEntry entry) =>
        JsonSerializer.Serialize(FieldsOf(entry)
            .Where(field => field.Value.Metadata.ValueGenerated == ValueGenerated.Never
                && (entry.State != EntityState.Modified || field.Value.IsModified))
            .ToDictionary(
                field => field.Name,
                field => AuditFields.Never.Contains(field.Name) ? AuditFields.NotRecorded : ChangeOf(entry.State, field.Value)));

    private static IEnumerable<(string Name, PropertyEntry Value)> FieldsOf(EntityEntry entry)
    {
        foreach (var value in entry.Properties) yield return (value.Metadata.Name, value);
        foreach (var complex in entry.ComplexProperties)
            foreach (var value in complex.Properties)
                yield return ($"{complex.Metadata.Name}.{value.Metadata.Name}", value);
    }

    private static object ChangeOf(EntityState state, PropertyEntry value) => new
    {
        old = state == EntityState.Added ? null : Stored(value.Metadata, value.OriginalValue),
        @new = state == EntityState.Deleted ? null : Stored(value.Metadata, value.CurrentValue),
    };

    private static object? Stored(IProperty property, object? value) =>
        property.GetTypeMapping().Converter is { } converter ? converter.ConvertToProvider(value) : value;
}
