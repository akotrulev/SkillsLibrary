using Microsoft.EntityFrameworkCore.Diagnostics;

namespace Samples.Tests.Concurrency;

internal sealed class MeetBeforeSaving(int parties) : SaveChangesInterceptor
{
    private readonly Rendezvous _meeting = new(parties);

    public override async ValueTask<InterceptionResult<int>> SavingChangesAsync(
        DbContextEventData eventData, InterceptionResult<int> result, CancellationToken cancellationToken = default)
    {
        await _meeting.ArriveAsync(cancellationToken);
        return result;
    }
}
