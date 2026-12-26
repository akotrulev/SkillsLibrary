# Tenants and audit trail

One database, several customers, a `tenant_id` on every table. Whether that is the right design, or each tenant needs its own schema or database, is decided in `data/_shared/schema-design`, "Multi-tenancy". The samples are for PostgreSQL and EF Core 10.

Both parts start from the same question: **for whom does this code run?** The answer is one scoped object.

- Who is calling
- Reads: a named filter
- Writes: the filter does not help
- Indexes: the tenant first
- Row-level security, the second barrier
- Audit trail
- Registration
- Tests

## Who is calling

```csharp
/// <summary>For whom this scope works. Set once: by the middleware for a request, by the worker for an item.</summary>
public sealed class CallerScope
{
    private Caller? _caller;

    public bool IsSet => _caller is not null;

    public Caller Caller => _caller ?? throw new InvalidOperationException("Nobody said for which tenant this scope works.");

    public void Set(Caller caller) =>
        _caller = _caller is null ? caller : throw new InvalidOperationException("The caller of a scope is set once.");
}
```

`Caller` is `record Caller(Guid TenantId, string Actor)`. A scope without one fails on its first query. That is the point: "no tenant" must never mean "all tenants".

**In a request it comes from the validated token**, never from the body, the query string or a header the client writes:

```csharp
public sealed class CallerMiddleware(RequestDelegate next)
{
    public Task InvokeAsync(HttpContext http, CallerScope scope)
    {
        if (http.User.HasClaim(claim => claim.Type == TenantIdentity.Claim)) scope.Set(http.User.Caller());
        return next(http);
    }
}
```

- `app.UseMiddleware<CallerMiddleware>()` stands after `UseAuthentication()` and `UseAuthorization()`
- The policies of the endpoints require the claim (`RequireClaim(TenantIdentity.Claim)`), so a token without a tenant gets `403`. How the claim gets into the token: the `auth0` and `cognito` skills
- When one user may work for several tenants, the choice in the URL is checked against the user's list on the server, before `Set`

**In a job or a consumer nobody is signed in.** The message carries the tenant, and the worker sets it in the scope of the item (`../../concurrency/SKILL.md`, "A worker"):

```csharp
public async Task HandleAsync(SupplierClosed message, CancellationToken ct)
{
    await using var scope = scopes.CreateAsyncScope();
    scope.ServiceProvider.GetRequiredService<CallerScope>().Set(new Caller(message.TenantId, "job:supplier-archiving"));
    await scope.ServiceProvider.GetRequiredService<SupplierWriter>().ArchiveAsync(message.SupplierId, ct);
}
```

- Put the tenant into every event. The outbox table of `concurrency` has no column for it, so it goes into the payload
- **A job for all tenants is a loop with one scope for each tenant**, not one scope without a filter
- The actor names the job, so the audit trail does not show an empty user

## Reads: a named filter

```csharp
public sealed class SuppliersDbContext(DbContextOptions<SuppliersDbContext> options, CallerScope scope) : DbContext(options)
{
    public Guid TenantId => scope.Caller.TenantId;
```

```csharp
public sealed class SupplierConfiguration : IEntityTypeConfiguration<Supplier>
{
    private readonly SuppliersDbContext _db = null!;
```

```csharp
builder.HasQueryFilter(SupplierFilters.Tenant, s => s.TenantId == _db.TenantId);
builder.HasQueryFilter(SupplierFilters.NotArchived, s => s.ArchivedAt == null);
```

- **The filter goes through a member of the context.** The model is built once and shared, but EF replaces the context in the expression with the one that runs the query. The `_db` field only gives the expression its type and stays null. A tenant copied into a local variable would be the first caller's for everyone
- The filter also applies to `Find`, to `ExecuteUpdate` and `ExecuteDelete`, and to a `FromSql` that returns entities
- **It does not apply to `SqlQuery<T>`, `ExecuteSql` and `COPY`**: they write `tenant_id = {tenant}` themselves
- **`IgnoreQueryFilters()` without a name opens every tenant.** Name the filter you drop: [`query-shapes.md`](query-shapes.md), "Named query filters"
- Before EF Core 10 an entity has one filter: join the conditions with `&&`, and do not use `IgnoreQueryFilters()` at all
- **`AddDbContextPool` does not work with this context**, because it takes something from the scope. `AddDbContextFactory` works with `ServiceLifetime.Scoped`

**Not inside a cache fill.** One fill serves several requests and goes on after the first has left, so a tenant read from the request can put one tenant's rows under another's key. There the tenant is an argument, in the query and in the key: `../../caching/SKILL.md`, "Fill".

A new table is where this breaks, so a test covers the whole model. It needs no database:

```csharp
public void Should_HaveTheTenantFilter_When_AnEntityIsInTheModel()
{
    var entities = _db.Model.GetEntityTypes().ToList();

    Assert.That(entities, Is.Not.Empty);
    Assert.That(entities.Where(entity => entity.FindDeclaredQueryFilter(SupplierFilters.Tenant) is null), Is.Empty);
}
```

A table that all tenants share, such as countries, is an exception listed by name in that test.

## Writes: the filter does not help

A query filter changes queries, and an `INSERT` is not one. **An `UPDATE` finds its row by the key, and by the version if there is one.** When a request's body is turned into an entity and passed to `Update`, the id of another tenant's row is enough to take that row over. Three habits close this:

1. **Load, then change.** The load is filtered, so a foreign id is "not found" and the answer is `404`, which does not tell that the row exists
2. **The tenant is a concurrency token**, so every `UPDATE` and `DELETE` that EF writes asks for it too:

```csharp
builder.Property(s => s.TenantId).HasColumnName("tenant_id").IsConcurrencyToken();
```

3. **A guard on every save** refuses a row of another tenant, whoever built it:

```csharp
private void RefuseOtherTenants(DbContext db)
{
    var written = db.ChangeTracker.Entries<ITenantOwned>()
        .Where(entry => entry.State is EntityState.Added or EntityState.Modified or EntityState.Deleted);
    if (written.Any(entry => entry.Entity.TenantId != scope.Caller.TenantId))
        throw new InvalidOperationException("A row of another tenant was about to be written.");
}
```

It is a `SaveChangesInterceptor` that overrides `SavingChanges` and `SavingChangesAsync`: with only one of them, the other way to save has no guard.

A child that points to a parent of another tenant is refused by a composite foreign key `(tenant_id, parent_id)`: `data/postgresql/references/data-modeling.md`.

## Indexes: the tenant first

Every query has `tenant_id = …`, so every index starts with it, the unique ones too, or two tenants cannot use the same name:

```csharp
builder.HasIndex(s => new { s.TenantId, s.Name })
    .IsUnique()
    .HasFilter("archived_at IS NULL")
    .HasDatabaseName("ux_suppliers_tenant_id_name");
```

With 50,000 rows of 100 tenants, the list by name starts at the tenant in this index and sorts nothing. A test over `GetIndexes()` finds the index that forgot it.

## Row-level security, the second barrier

The filter is code, and code is forgotten: one raw SQL statement is enough. **Where a leak would be severe (health, money, a competitor's data), the database refuses too.** The migration creates the policies with `migrationBuilder.Sql(TenantPolicies.Sql)`:

```csharp
public const string Sql = """
    ALTER TABLE suppliers ENABLE ROW LEVEL SECURITY;
    ALTER TABLE suppliers FORCE ROW LEVEL SECURITY;
    CREATE POLICY tenant_only ON suppliers
        USING (tenant_id = current_setting('app.tenant_id')::uuid);

    ALTER TABLE audit_log ENABLE ROW LEVEL SECURITY;
    ALTER TABLE audit_log FORCE ROW LEVEL SECURITY;
    CREATE POLICY tenant_only ON audit_log
        USING (tenant_id = current_setting('app.tenant_id')::uuid);

    GRANT SELECT, INSERT, UPDATE ON suppliers TO app_rw;
    GRANT SELECT, INSERT ON audit_log TO app_rw;
    """;
```

An interceptor names the tenant each time EF opens a connection:

```csharp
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
```

- **The service connects as a role of its own that owns nothing.** A superuser and a role with `BYPASSRLS` ignore every policy without a word, so a test that connects as `postgres` proves nothing
- **No tenant is an error, not an empty result**: `current_setting` fails when the setting is missing, and the cast fails when it is empty. With `current_setting(…, true)` the query would return no rows and nobody would look for the reason
- The policy also checks what is written: `USING` without a `WITH CHECK` applies to both
- **The setting ends with the connection's turn.** Npgsql resets a pooled connection before the next user gets it. Do not set `No Reset On Close=true`
- **That is also why this form does not work behind PgBouncer in transaction mode**, where two statements may run on two server connections. There, set it with `is_local = true` inside a transaction that holds the queries too
- It costs one more round trip for each connection opened. A transaction opens one for all its statements
- `FORCE` applies the policy to the owner as well, so a migration that changes data sets `app.tenant_id` for each tenant, or runs as a role with `BYPASSRLS`

Roles, grants and the cost of a policy: `data/postgresql/references/security.md`. SQL Server has security policies and `SESSION_CONTEXT`: `data/sqlserver/references/security.md`.

## Audit trail

**Who changed what, when, from what to what**, for the tables where someone will ask: money, permissions, settings, contract terms. It is not the application's log, which is sampled, deleted after weeks and lost when the process dies.

An interceptor adds the entries to the same `SaveChangesAsync`, so change and entry commit together or not at all:

```csharp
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
```

```csharp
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
```

A change of terms is stored as `{"PaymentDays": {"new": 60, "old": 30}, "CreditLimit.Minor": {"new": 250000, "old": 100000}}`.

- **`entry.Properties` does not contain complex types.** Without the second loop a change of a `Money` leaves an entry that says nothing. Complex types inside others need one more level
- **The first two lines matter when a save is repeated on the same context**, as after a concurrency conflict: they drop the entries of the failed attempt. A retry by the execution strategy does not run the interceptor again
- With a database identity the key of a new row is not known yet when the entry is made. Use ids the application makes, or a trigger
- A row that the database deletes by cascade is not in the tracker and gets no entry

### Fields never recorded

```csharp
/// <summary>The log says that these changed, never from what to what.</summary>
public static readonly FrozenSet<string> Never = new[] { nameof(Supplier.Iban) }.ToFrozenSet();
```

The entry then says `{"Iban": "not recorded"}`. Passwords, tokens, bank accounts, health data and whatever must be erasable go in. **The list does not grow by itself**: go through it with each new column, and say in the report which ones you added. What is recorded is personal data as well, with a retention period of its own.

### Changes the interceptor does not see

**`ExecuteUpdate`, `ExecuteDelete`, raw SQL and `COPY` write no entry.** In order of preference:

1. Few rows: load them, change them, save
2. Many rows: one entry for the whole statement, in the same transaction:

```csharp
db.ChangeTracker.Clear();
await using var transaction = await db.Database.BeginTransactionAsync(token);
var changed = await db.Suppliers
    .Where(s => s.PaymentDays != days)
    .ExecuteUpdateAsync(set => set.SetProperty(s => s.PaymentDays, days), token);
if (changed == 0) return 0;

db.Audit.Add(AuditEntry.Of(
    scope.Caller, clock.GetUtcNow(), "BulkModified", "suppliers", "*",
    JsonSerializer.Serialize(new { PaymentDays = new { @new = days }, rows = changed })));
await db.SaveChangesAsync(token);
await transaction.CommitAsync(token);
return changed;
```

   It runs inside the execution strategy (`../SKILL.md`, "Transactions"). The old values are gone; when they are needed, take the third way
3. Several services write the table, or the old value of every row is required by law: a trigger, which nobody can forget (`data/postgresql/references/security.md`, "Audit")

### The table

```csharp
builder.HasIndex(a => new { a.TenantId, a.Subject, a.SubjectId, a.At, a.Id })
    .IsDescending(false, false, false, true, true)
    .HasDatabaseName("idx_audit_log_tenant_id_subject_at_id");
```

- `Subject` is the table's name and not the class's, which someone will rename
- **The service may add and read, not change**: the grants above give it no `UPDATE` and no `DELETE` on this table
- It only grows. A table with many writes is partitioned by month from the start, and old months are dropped

## Registration

```csharp
services.TryAddSingleton(TimeProvider.System);
services.AddScoped<CallerScope>();
services.AddScoped<TenantGuard>();
services.AddScoped<AuditInterceptor>();
services.AddDbContext<SuppliersDbContext>((provider, options) => options
    .UseNpgsql(connectionString, npgsql => npgsql.EnableRetryOnFailure(maxRetryCount: 3))
    .AddInterceptors(provider.GetRequiredService<TenantGuard>(), provider.GetRequiredService<AuditInterceptor>()));
```

The interceptors are scoped, because they hold the caller and the entries of one context. Row-level security adds its own with `ConfigureDbContext`.

## Tests

Without a database: the two tests over the model, and the middleware with a token that says one tenant and a query string that says another.

With a real database, which is the `qa-api-dotnet` peer's part. Give it this list:

- Tenant A lists, and sees only its own rows; A asks for an id of B, and gets "not found"
- Both tenants use one service provider, one after the other. A tenant frozen in the model shows only here
- A bulk update by A leaves the rows of B as they were
- A row built for B is refused, and so is an entity of A with the id of B's row
- As the application's role: a query without any filter returns the rows of A only; raw SQL for B is refused
- The audit entry cannot be written, and the change is not there either; and the other way round
- The first commit fails and is retried: one change, one entry
- A hidden field changes, and its value is nowhere in the log

Read 2026-12-26: Microsoft's pages on query filters, multi-tenancy, context pooling, interceptors and complex types; PostgreSQL's on row security policies and `set_config`; Npgsql's on pooled connections and PgBouncer.
