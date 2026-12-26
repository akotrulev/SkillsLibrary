using System.Diagnostics.CodeAnalysis;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;
using Microsoft.Extensions.DependencyInjection;
using Samples.Concurrency;
using Testcontainers.PostgreSql;

namespace Samples.Tests.Concurrency;

internal sealed class BookingsDatabase : IAsyncDisposable
{
    public static readonly DateTimeOffset Noon = new(2026, 12, 1, 12, 0, 0, TimeSpan.Zero);

    private readonly PostgreSqlContainer _container = new PostgreSqlBuilder("postgres:18-alpine").Build();

    [SuppressMessage("ApiDesign", "RS0030", Justification = "The schema of a container this test run created.")]
    public async Task StartAsync()
    {
        await _container.StartAsync();
        await using var db = NewContext();
        await db.Database.EnsureCreatedAsync();
    }

    public BookingsDbContext NewContext(params IInterceptor[] interceptors)
    {
        var services = new ServiceCollection().AddBookings(_container.GetConnectionString());
        services.ConfigureDbContext<BookingsDbContext>(options => options.AddInterceptors(interceptors));
        return services.BuildServiceProvider().GetRequiredService<BookingsDbContext>();
    }

    /// <summary>A context a test may open a transaction on, and whose commands fail instead of waiting for a lock.</summary>
    public BookingsDbContext NewContextWithoutRetries() => new(
        new DbContextOptionsBuilder<BookingsDbContext>()
            .UseNpgsql(_container.GetConnectionString(), npgsql => npgsql.CommandTimeout(5))
            .Options);

    public async Task<T> SaveAsync<T>(T entity) where T : class
    {
        await using var db = NewContext();
        db.Add(entity);
        await db.SaveChangesAsync();
        return entity;
    }

    public Task<Session> AddSessionAsync(int waitlistLimit = 0) =>
        SaveAsync(new Session { Id = Guid.CreateVersion7(), WaitlistLimit = waitlistLimit });

    public ValueTask DisposeAsync() => _container.DisposeAsync();
}
