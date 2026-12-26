using System.Diagnostics;

namespace Samples.Concurrency;

public static class BookingsTelemetry
{
    public static readonly ActivitySource Source = new("App.Bookings");
}
