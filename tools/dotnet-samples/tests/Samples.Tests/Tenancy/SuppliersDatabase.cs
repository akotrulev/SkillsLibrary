using System.Diagnostics.CodeAnalysis;
using System.Runtime.CompilerServices;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Time.Testing;
using Npgsql;
using Samples.MoneyAndTime;
using Samples.Tenancy;
using Testcontainers.PostgreSql;

namespace Samples.Tests.Tenancy;

internal sealed class SuppliersDatabase : IAsyncDisposable
{
    public static readonly DateTimeOffset Noon = new(2026, 12, 1, 12, 0, 0, TimeSpan.Zero);

    private readonly PostgreSqlContainer _container = new PostgreSqlBuilder("postgres:18-alpine").Build();

    [SuppressMessage("ApiDesign", "RS0030", Justification = "The schema of a container this test run created.")]
    public async Task StartAsync()
    {
        await _container.StartAsync();
        await using var scope = NewScope(NewCaller());
        var db = scope.ServiceProvider.GetRequiredService<SuppliersDbContext>();
        await db.Database.EnsureCreatedAsync();
        await db.Database.ExecuteSqlRawAsync("CREATE ROLE app_rw LOGIN PASSWORD 'app_rw'");
        await db.Database.ExecuteSqlRawAsync(TenantPolicies.Sql);
    }

    public static Caller NewCaller(string actor = "auth0|anna") => new(Guid.CreateVersion7(), actor);

    public static NewSupplier NewSupplier(string name) =>
        new(name, "BG80BNBG96611020345678", 30, Money.OfMinor(100_000, Currency.Of("EUR")));

    /// <summary>The scope of one request or one job. The owner of the tables is a superuser, so row security does not apply.</summary>
    public AsyncServiceScope NewScope(Caller? caller, params IInterceptor[] interceptors) =>
        Open(caller, Services(_container.GetConnectionString(), interceptors));

    /// <summary>The application's own role, for which row security applies. Scopes with the same pool name share connections.</summary>
    public AsyncServiceScope NewRestrictedScope(Caller? caller, [CallerMemberName] string pool = "") =>
        Open(caller, Services(AppConnectionString(pool)).AddSupplierRowSecurity());

    public async Task<Guid> RegisterAsync(Caller caller, string name)
    {
        await using var scope = NewScope(caller);
        return await scope.ServiceProvider.GetRequiredService<SupplierWriter>()
            .RegisterAsync(NewSupplier(name), CancellationToken.None);
    }

    public async Task<IReadOnlyList<AuditEntry>> AuditOfAsync(Caller caller)
    {
        await using var scope = NewScope(caller);
        return await scope.ServiceProvider.GetRequiredService<SuppliersDbContext>().Audit
            .AsNoTracking().OrderBy(a => a.At).ThenBy(a => a.Id).ToListAsync();
    }

    public ServiceProvider NewServices() => Services(_container.GetConnectionString()).BuildServiceProvider(validateScopes: true);

    public ValueTask DisposeAsync() => _container.DisposeAsync();

    private string AppConnectionString(string pool) =>
        new NpgsqlConnectionStringBuilder(_container.GetConnectionString())
        {
            Username = "app_rw",
            Password = "app_rw",
            ApplicationName = pool,
        }.ToString();

    private static IServiceCollection Services(string connectionString, params IInterceptor[] interceptors)
    {
        var services = new ServiceCollection()
            .AddSingleton<TimeProvider>(new FakeTimeProvider(Noon))
            .AddSuppliers(connectionString);
        return services.ConfigureDbContext<SuppliersDbContext>(options => options.AddInterceptors(interceptors));
    }

    private static AsyncServiceScope Open(Caller? caller, IServiceCollection services)
    {
        var scope = services.BuildServiceProvider(validateScopes: true).CreateAsyncScope();
        if (caller is not null) scope.ServiceProvider.GetRequiredService<CallerScope>().Set(caller);
        return scope;
    }
}
