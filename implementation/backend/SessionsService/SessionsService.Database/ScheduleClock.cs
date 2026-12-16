using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;

namespace SessionsService.Database;

internal sealed class ScheduleClock(PostgresSessions store, TimeProvider time, ILogger<ScheduleClock> logger) : BackgroundService
{
    protected override async Task ExecuteAsync(CancellationToken ct) {
        using var ticks = new PeriodicTimer(TimeSpan.FromMilliseconds(500), time);
        do {
            try { await store.ProcessClock(ct); }
            catch (Exception ex) when (!ct.IsCancellationRequested) {
                logger.LogWarning("Schedule processing will retry ({FailureType}).", ex.GetType().Name);
            }
        } while (await ticks.WaitForNextTickAsync(ct));
    }
}