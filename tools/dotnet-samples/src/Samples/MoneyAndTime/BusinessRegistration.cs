using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Options;

namespace Samples.MoneyAndTime;

public static class BusinessRegistration
{
    public static IServiceCollection AddBusinessCalendar(this IServiceCollection services)
    {
        services.AddOptions<BusinessOptions>()
            .BindConfiguration("Business")
            .Validate(
                business => TimeZoneInfo.TryFindSystemTimeZoneById(business.TimeZone, out var zone) && zone.HasIanaId,
                "Business:TimeZone is not an IANA time zone this machine knows.")
            .ValidateOnStart();
        services.TryAddSingleton(TimeProvider.System);
        return services.AddSingleton(provider => new BusinessCalendar(
            provider.GetRequiredService<TimeProvider>(),
            TimeZoneInfo.FindSystemTimeZoneById(provider.GetRequiredService<IOptions<BusinessOptions>>().Value.TimeZone)));
    }
}
