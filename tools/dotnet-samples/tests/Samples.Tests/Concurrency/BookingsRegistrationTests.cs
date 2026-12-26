using Microsoft.AspNetCore.Builder;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Samples.Concurrency;

namespace Samples.Tests.Concurrency;

public sealed class BookingsRegistrationTests
{
    [Test]
    public async Task Should_StopTheServerBeforeTheWorkers_When_TheHostStops()
    {
        var builder = WebApplication.CreateBuilder(["--environment=Development"]);
        builder.Services.AddBookings("Host=unused");
        builder.Services.AddSingleton<IMessagePublisher>(new RecordingPublisher());
        await using var app = builder.Build();

        var startOrder = app.Services.GetServices<IHostedService>().Select(service => service.GetType().Name).ToList();

        Assert.That(startOrder.IndexOf("GenericWebHostService"), Is.EqualTo(startOrder.Count - 1));
        Assert.That(startOrder, Is.SupersetOf(new[] { nameof(OutboxWorker), nameof(ReminderWorker) }));
    }
}
